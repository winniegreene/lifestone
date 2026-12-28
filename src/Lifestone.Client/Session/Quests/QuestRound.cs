using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Quests;

/// <summary>What a walk to a quest's place asks of the buff bot's round from where she stands (<see cref="QuestStep.RoundSeconds"/>; docs/session.md section 58).</summary>
public static class QuestRound
{
    /// <summary>
    /// The seconds the round has to last for the walk from <paramref name="from"/> to <paramref name="to"/>; 0 when nothing on it asks for the round. A step's own seconds count from where the step before it ended, so they are asked only
    /// of one who stands in a place on the way that asks for the round. From anywhere else the way leads through each such place, and the most that a step into one of them asks for is asked.
    /// </summary>
    /// <param name="quests">The quests whose steps ask.</param>
    /// <param name="routes">The routes with the quests' own places (<see cref="TravelRoutes.OfQuests"/>).</param>
    /// <param name="from">The cell she stands in, 0 when it is not known.</param>
    /// <param name="to">The cell the walk goes to.</param>
    /// <param name="own">What the walk's own step asks for, or null: it asks for nothing, or the walk is no step's.</param>
    public static int SecondsFor(IEnumerable<Quest> quests, TravelRoutes routes, uint from, uint to, int? own = null)
    {
        ArgumentNullException.ThrowIfNull(quests);
        ArgumentNullException.ThrowIfNull(routes);
        var way = routes.OfQuestsOnTheWayTo((ushort)(to >> 16));
        var asking = quests.SelectMany(q => q.Steps).Where(s => s is { Kind: QuestStepKind.Go, RoundSeconds: not null, Place: { } place } && way.Contains((ushort)(place.Cell >> 16))).ToList();
        return own is { } seconds && asking.Any(s => s.Place!.Cell >> 16 == from >> 16) ? seconds : asking.Max(s => s.RoundSeconds) ?? own ?? 0;
    }
}
