using System.Globalization;

namespace Lifestone.Client.Session.Rating;

/// <summary>One kind of a ground as the target choice reads it.</summary>
/// <param name="Wcid">The kind.</param>
/// <param name="Slots">The slots of the ground that hold it.</param>
/// <param name="Xp">The experience a kill gives her.</param>
/// <param name="SecondsPerKill">Her seconds a kill, or null when the rating has none.</param>
/// <param name="DeathAlone">Her chance of dying against one alone, or null when the rating has none.</param>
public readonly record struct RatedTargetKind(uint Wcid, int Slots, double Xp, double? SecondsPerKill, double? DeathAlone);

/// <summary>
/// Which kinds of a ground she hunts, by the rating (the owner's ruling 6 of m6-plan.md D146): a kind is a target when hunting it does not lower her experience an hour. Over one respawn cycle she kills every
/// slot of the kinds she hunts once; the hour's experience is that sum over the cycle, or over the seconds the kills take when they take longer than the cycle. A kind is dropped while dropping it raises that figure.
/// </summary>
public static class RatedTargets
{
    /// <summary>The roles: for each kind, whether it is a target, and why.</summary>
    /// <param name="kinds">The ground's kinds.</param>
    /// <param name="cycleSeconds">The seconds from a kill to the slot's next creature (the generators' delay), 0 when not known: she is then counted as never waiting.</param>
    /// <param name="standSeconds">The seconds a kill she spends beside its casts (<c>SpotPace.StandSecondsPerKill</c>).</param>
    /// <param name="deathBar">The death chance at or under which one alone is won.</param>
    public static IReadOnlyDictionary<uint, (bool Target, string Why)> Choose(IReadOnlyList<RatedTargetKind> kinds, double cycleSeconds, double standSeconds, double deathBar)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        var roles = new Dictionary<uint, (bool, string)>();
        var hunted = new List<RatedTargetKind>();
        foreach (var k in kinds)
        {
            if (k.SecondsPerKill is not > 0 || k.DeathAlone is null)
            {
                roles[k.Wcid] = (false, "the rating has no kill of it for her");
            }
            else if (k.DeathAlone > deathBar)
            {
                roles[k.Wcid] = (false, string.Create(CultureInfo.InvariantCulture, $"one alone is lost: a death chance of {k.DeathAlone.Value * 100:0.###}%, over the bar {deathBar * 100:0.###}% (GroupRating)"));
            }
            else if (k.Xp <= 0 || k.Slots <= 0)
            {
                roles[k.Wcid] = (false, "it gives her no experience");
            }
            else
            {
                hunted.Add(k);
            }
        }

        double Rate(IEnumerable<RatedTargetKind> set)
        {
            var (xp, busy) = (0.0, 0.0);
            foreach (var k in set)
            {
                xp += k.Slots * k.Xp;
                busy += k.Slots * (k.SecondsPerKill!.Value + standSeconds);
            }

            return busy <= 0 ? 0 : 3600.0 * xp / Math.Max(cycleSeconds, busy);
        }

        while (hunted.Count > 1)
        {
            var with = Rate(hunted);
            var worst = hunted.MinBy(k => k.Xp / (k.SecondsPerKill!.Value + standSeconds));
            var without = Rate(hunted.Where(k => k.Wcid != worst.Wcid));
            if (without <= with)
            {
                break;
            }

            hunted.Remove(worst);
            roles[worst.Wcid] = (false, string.Create(CultureInfo.InvariantCulture, $"hunting it would lower her experience an hour: {with:N0} with it, {without:N0} without (RatedTargets, a respawn cycle of {cycleSeconds:0} s)"));
        }

        var kept = Rate(hunted);
        foreach (var k in hunted)
        {
            roles[k.Wcid] = (true, string.Create(CultureInfo.InvariantCulture, $"hunting it does not lower her experience an hour ({kept:N0} over the kinds hunted; {k.Xp:0} XP in {k.SecondsPerKill!.Value:0.#} s a kill; one alone a death chance of {k.DeathAlone!.Value * 100:0.###}%)"));
        }

        return roles;
    }
}
