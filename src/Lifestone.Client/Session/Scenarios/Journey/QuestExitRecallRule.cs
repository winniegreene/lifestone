using System.Globalization;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The quest walk's way out of a dungeon: <c>/lifestone</c> (GameAction 0x0063; ACE <c>Player.HandleActionTeleToLifestone</c>, <c>Player_Location.cs</c>) when it brings her to the quest's next
/// place sooner than the dungeon's own exit portal does. <c>--quest-exit-recall</c>, off by default; the rule is in docs/autopilot-rules.md and docs/session.md section 80.
/// </summary>
public static class QuestExitRecallRule
{
    /// <summary>The option's name.</summary>
    public const string Option = "--quest-exit-recall";

    /// <summary>ACE's <c>MotionCommand.LifestoneRecall</c> (<c>Player_Location.cs</c>, <c>HandleActionTeleToLifestone</c>: the delay before the teleport is this motion's animation length).</summary>
    public const uint LifestoneRecallMotion = 0x10000153;

    /// <summary>What a decision read: the metres of each leg, her run speed and the recall's delay.</summary>
    /// <param name="WalkToExitMetres">Her straight line to the exit portal's front (a lower bound of the walk).</param>
    /// <param name="ExitToDestinationMetres">From the exit's arrival to the quest's next place.</param>
    /// <param name="LifestoneToDestinationMetres">From her bound lifestone to the quest's next place.</param>
    /// <param name="RunMetresPerSecond">Her run speed.</param>
    /// <param name="RecallDelaySeconds">ACE's delay before the teleport.</param>
    public readonly record struct Input(double WalkToExitMetres, double ExitToDestinationMetres, double LifestoneToDestinationMetres, double RunMetresPerSecond, double RecallDelaySeconds);

    /// <summary>The choice and both times.</summary>
    /// <param name="Recall">True: use <c>/lifestone</c>.</param>
    /// <param name="WalkSeconds">The walk out and on to the place.</param>
    /// <param name="RecallSeconds">The recall's delay and the walk from the lifestone to the place.</param>
    public readonly record struct Decision(bool Recall, double WalkSeconds, double RecallSeconds)
    {
        /// <summary>The times, for the log.</summary>
        public string Text => string.Create(CultureInfo.InvariantCulture, $"walk out {WalkSeconds:0} s, recall {RecallSeconds:0} s: {(Recall ? "recall" : "walk")}");
    }

    /// <summary>The recall when its time is under the walk's; the walk when the speed is not known.</summary>
    /// <param name="input">The legs.</param>
    public static Decision Decide(Input input)
    {
        if (input.RunMetresPerSecond <= 0)
        {
            return new Decision(false, double.PositiveInfinity, double.PositiveInfinity);
        }

        var walk = (input.WalkToExitMetres + input.ExitToDestinationMetres) / input.RunMetresPerSecond;
        var recall = input.RecallDelaySeconds + (input.LifestoneToDestinationMetres / input.RunMetresPerSecond);
        return new Decision(recall < walk, walk, recall);
    }

    /// <summary>
    /// Whether step <paramref name="index"/> is a walk to a dungeon's exit portal whose use is followed by a go step outside: the quest's items are all collected and its next place is out of the dungeon.
    /// Never for a quest that marks <see cref="Quest.NeedsExit"/>. On a yes, <paramref name="resume"/> is the step the run goes on at after a recall (the go step after the portal's use).
    /// </summary>
    /// <param name="quest">The quest.</param>
    /// <param name="index">The go step's index.</param>
    /// <param name="resume">The index of the next place's go step, else -1.</param>
    public static bool IsDungeonExit(Quest quest, int index, out int resume)
    {
        resume = -1;
        if (quest.NeedsExit || index + 2 >= quest.Steps.Count)
        {
            return false;
        }

        var (go, use, next) = (quest.Steps[index], quest.Steps[index + 1], quest.Steps[index + 2]);
        if (go.Kind != QuestStepKind.Go || go.Place is not { } here || use.Kind != QuestStepKind.Use || use.Place is not { } exitArrival || next.Kind != QuestStepKind.Go || next.Place is not { } there)
        {
            return false;
        }

        // the walk's place is inside a dungeon cell, the portal's arrival is in another landblock, and the next place is not the dungeon's
        if ((here.Cell & 0xFFFF) < 0x100 || (here.Cell >> 16) == (exitArrival.Cell >> 16) || (there.Cell >> 16) == (here.Cell >> 16))
        {
            return false;
        }

        resume = index + 2;
        return true;
    }
}
