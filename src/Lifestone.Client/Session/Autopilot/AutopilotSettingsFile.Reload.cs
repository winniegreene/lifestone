namespace Lifestone.Client.Session.Autopilot;

public static partial class AutopilotSettingsFile
{
    // Compare parsed values, including defaults on deletion. Keep the launch options out of the
    // new rules even when live and next-launch edits share a file.
    internal static (List<string> Live, List<string> Restart) PrepareReload(AutopilotSettings current, AutopilotSettings next,
        IReadOnlySet<string>? launchOptions = null, List<string>? notes = null)
    {
        var before = Wanted(current, lootKeys: true, OptionalRows);
        var after = Wanted(next, lootKeys: true, OptionalRows);
        var live = new List<string>();
        var restart = new List<string>();
        foreach (var pair in after.Keys.Union(before.Keys))
        {
            var old = before.GetValueOrDefault(pair);
            var value = after.GetValueOrDefault(pair);
            if (old == value)
            {
                continue;
            }

            var (section, key) = pair;
            var change = $"[{section}] {key}  {old ?? "(absent)"} -> {value ?? "(removed)"}";
            if (section is "Settings" or DisplaySection && RowByKey[key] is { AtStart: true } row)
            {
                row.Value.Set(next, old!);
                restart.Add(change);
            }
            else if (section == "Settings" && RowByKey[key] is { Run: { } run } pinned && launchOptions?.Contains(run.Option) == true)
            {
                pinned.Value.Set(next, old!);
                notes?.Add($"Launch override: {run.Option} keeps control of {key}.");
            }
            else if (section == "Quests" && value == NowWord)
            {
                // 'now' requests a job at launch. Never start or replace a job during a reload.
                restart.Add(change);
                RestoreQuest(current, next, key);
            }
            else
            {
                live.Add(change);
            }
        }

        // Two overlapping ranges in a different order can change the destination without changing a value.
        if (!current.Grounds.Keys.SequenceEqual(next.Grounds.Keys) && current.Grounds.Keys.ToHashSet().SetEquals(next.Grounds.Keys))
        {
            live.Add("[Grounds] priority order changed");
        }

        return (live, restart);
    }

    private static void RestoreQuest(AutopilotSettings current, AutopilotSettings next, string key)
    {
        next.QuestsNow.Remove(key);
        if (current.QuestLevelsOf(key) is { } levels)
        {
            next.SetQuestLevels(key, levels);
        }
        else if (current.Quests.TryGetValue(key, out var use))
        {
            next.SetQuestWord(key, use);
        }
        else
        {
            next.Quests.Remove(key);
        }
    }
}
