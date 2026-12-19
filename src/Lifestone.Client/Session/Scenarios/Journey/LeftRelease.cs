namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>Resume fighting an attacker left for range after a fresh attack within reach.
/// For a shared name, prefer the creatures whose motion identifies the player as their target.</summary>
internal static class LeftRelease
{
    // Several notifications can arrive in one frame. Use the count to order them when the clock ties.
    internal static bool AttackedAgain(double leftAt, int attacksThen, double heardAt, int attacksNow) =>
        heardAt > leftAt || (heardAt == leftAt && attacksNow > attacksThen);

    /// <summary>Whether a left creature is released, from the three facts the rule reads.</summary>
    /// <param name="forRange">True when it was left for standing beyond her reach.</param>
    /// <param name="attackedAgain">True when its name was heard attacking her again since it was left.</param>
    /// <param name="planarMetres">Its planar distance from her, NaN when not read.</param>
    /// <param name="reach">The reach it was left with.</param>
    internal static bool IsDue(bool forRange, bool attackedAgain, double planarMetres, double reach) =>
        forRange && attackedAgain && (double.IsNaN(planarMetres) || planarMetres <= reach);

    /// <summary>Takes every due creature out of <paramref name="left"/> and tells <paramref name="released"/> of each, after its removal.</summary>
    /// <typeparam name="T">The fight's record of a left creature.</typeparam>
    /// <param name="left">The creatures left, by guid.</param>
    /// <param name="scratch">A list the owner may clear and fill.</param>
    /// <param name="read">The record's range flag, its reach and the fight's own "attacked again" read.</param>
    /// <param name="planarMetres">The planar metres from her to a guid, NaN when not read.</param>
    /// <param name="released">Told the guid and its record.</param>
    /// <param name="rule">The shared rule's reads, or null: every due creature is released, as today.</param>
    internal static void Release<T>(Dictionary<uint, T> left, List<uint> scratch, Func<T, (bool ForRange, bool AttackedAgain, double Reach)> read, Func<uint, double> planarMetres, Action<uint, T> released, SharedRelease<T>? rule = null)
    {
        if (left.Count == 0)
        {
            return;
        }

        scratch.Clear();
        foreach (var (guid, record) in left)
        {
            var (forRange, attackedAgain, reach) = read(record);
            if (IsDue(forRange, attackedAgain, planarMetres(guid), reach))
            {
                scratch.Add(guid);
            }
        }

        if (rule is not null && scratch.Count > 1)
        {
            Narrow(left, scratch, planarMetres, read, rule);
        }

        foreach (var guid in scratch)
        {
            var record = left[guid];
            left.Remove(guid);
            released(guid, record);
        }
    }

    /// <summary>
    /// The shared rule over the creatures due this frame: for each kind (its name) with more than one due, the ones she can tell attacked (in reach and facing her) are the ones released, when she can tell some and not all.
    /// </summary>
    private static void Narrow<T>(Dictionary<uint, T> left, List<uint> due, Func<uint, double> planarMetres, Func<T, (bool ForRange, bool AttackedAgain, double Reach)> read, SharedRelease<T> rule)
    {
        foreach (var kind in due.Select(guid => rule.KindOf(left[guid])).Distinct(StringComparer.Ordinal).ToList())
        {
            var group = due.Where(guid => rule.KindOf(left[guid]) == kind).ToList();
            var told = group.Where(guid => planarMetres(guid) is var metres && !double.IsNaN(metres) && metres <= read(left[guid]).Reach && rule.FacesHer(guid)).ToList();
            if (group.Count < 2 || told.Count == 0 || told.Count == group.Count)
            {
                continue;
            }

            due.RemoveAll(guid => group.Contains(guid) && !told.Contains(guid));
        }
    }
}

/// <summary>The shared release rule's inputs (<see cref="LeftRelease.Release{T}"/>).</summary>
/// <typeparam name="T">The fight's record of a left creature.</typeparam>
/// <param name="KindOf">A record's kind: its name.</param>
/// <param name="FacesHer">True when the creature is facing her now (its motion names her).</param>
internal sealed record SharedRelease<T>(Func<T, string> KindOf, Func<uint, bool> FacesHer);
