using Lifestone.Client.Diagnostics;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// Her settings file's word for a quest where more than the ladder reads it (<c>[Quests]</c>; docs/session.md section 220, "Quests in play"): how many times she completed it, which the file's <c>once</c> is read against, and the
/// villa's stone fetches, which the villa schedule asks for by their words.
/// </summary>
public sealed partial class AutopilotScenario
{
    private readonly HashSet<string> _villaWordNoted = new(StringComparer.Ordinal);

    /// <summary>How many times she completed the quest (her quest timers): what the file's <c>once</c> is read against.</summary>
    /// <param name="key">The quest's key.</param>
    internal int QuestCompletions(string key) => _context.QuestTimersInUse.Get(key)?.Completions ?? 0;

    /// <summary>The quest timers this run reads, for a scripted test to give its own records.</summary>
    internal Quests.QuestTimers QuestTimersForTest => _context.QuestTimersInUse;

    /// <summary>
    /// True unless her settings file keeps her from running the villa's stone fetch <paramref name="key"/> by herself (<c>off</c>, <c>command</c>, levels she is not at, or <c>once</c> after one fetch): the fetch is a quest like
    /// any other. A run whose quest picks a command line gave (a selection) leaves the villa's fetches to the villa's own schedule, as before. Each refusal is named once.
    /// </summary>
    /// <param name="key">The stone fetch's quest key.</param>
    private bool VillaFetchWordAllows(string key)
    {
        if (!_options.QuestsByFile || Picks().Refusal(key) is not { } refused)
        {
            return true;
        }

        if (_villaWordNoted.Add(key + ":" + refused))
        {
            _log.Info(LogCategory, $"villa: the stone fetch {key} is not run: {refused}");
        }

        return false;
    }
}
