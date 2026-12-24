using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Fighter;

/// <summary>Associates an unclaimed corpse with a recent kill.</summary>
internal static class CorpseSearch
{
    // A kill can be recognized on the same frame as the corpse's CreateObject.
    internal const double EarlyCreateSeconds = 1;

    internal static bool Waiting(double now, double killedAt, double appearanceSeconds) =>
        now - killedAt < appearanceSeconds;

    internal static uint Find(GameState state, string name, CellFrame? position, double killedAt, double appearanceSeconds, double metres,
        Func<uint, bool>? claimed = null, CellFrame? reportedPosition = null)
    {
        if (position is not { } where)
        {
            return 0;
        }

        var origin = where.ToGlobal();
        var reported = reportedPosition?.ToGlobal();
        var bestDistance = metres;
        var best = 0u;
        foreach (var corpse in state.Objects.All)
        {
            if (corpse.Position is not { } lies || (corpse.DescriptionFlags & WorldObjectTable.CorpseFlag) == 0
                || corpse.CreatedAt < killedAt - EarlyCreateSeconds || corpse.CreatedAt > killedAt + appearanceSeconds
                || !MageLootRules.IsCorpseOf(corpse.Name, name))
            {
                continue;
            }

            var spot = lies.ToGlobal();
            var distance = spot.DistanceTo(origin);
            // The server creates the corpse at its own death position. The rendered
            // creature and the most recent server position can differ.
            if (reported is { } wire)
            {
                distance = Math.Min(distance, spot.DistanceTo(wire));
            }

            if (distance <= bestDistance && claimed?.Invoke(corpse.Guid) != true)
            {
                (best, bestDistance) = (corpse.Guid, distance);
            }
        }

        return best;
    }
}
