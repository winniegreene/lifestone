namespace Lifestone.Client.Session.Vitals;

/// <summary>
/// M6 14 the losing race's per-kind incoming, as one function so the vitals guard's race (<c>AutopilotVitalsGuard.IncomingNow</c>) and the fight's target switch (<see cref="TargetSwitch"/>, M6 14 tactics) read a kind the same way.
/// A kind's hits over the seconds since its first attack in this attack: once its attacks span the whole of <see cref="RecentHits.AverageSeconds"/> (and it is not new: <see cref="NewKindSeconds"/>, <see cref="NewKindHits"/>), its
/// hits over that window are the whole measure; before that, its hits over the window plus the derived rate of the ones of it on her for the part of the window it was not yet heard in, never under that derived rate (the
/// guard's 06:17:07, 04:54:27 and 07:51:27 UTC lessons, said in its notes); with no derived rate read, its hits over its span, the span never under <see cref="NewKindSeconds"/>. Pure.
/// </summary>
public static class KindIncoming
{
    /// <summary>A kind heard under this many seconds ago reads at least its derived rate (the recent hits' window, <see cref="RecentHits.RecentSeconds"/>).</summary>
    public const double NewKindSeconds = RecentHits.RecentSeconds;

    /// <summary>A kind with fewer attacks heard than this reads at least its derived rate (Lifestone's own: two hits are one interval).</summary>
    public const int NewKindHits = 3;

    /// <summary>True when the kind's attacks span the whole of <see cref="RecentHits.AverageSeconds"/> and it is not new: its measure alone is its rate (no derived rate is read).</summary>
    /// <param name="since">The seconds since its first attack in this attack.</param>
    /// <param name="attacks">Its attacks in this attack, hits and attacks that took nothing alike.</param>
    /// <param name="isNew">True while it is new.</param>
    public static bool Whole(double since, int attacks, out bool isNew)
    {
        isNew = since < NewKindSeconds || attacks < NewKindHits;
        return !isNew && since >= RecentHits.AverageSeconds;
    }

    /// <summary>
    /// The fewest of a kind that make <paramref name="attacks"/> attacks over <paramref name="since"/> seconds at one attack each every <paramref name="attackSeconds"/> (its derived cadence, ACE's attack loop): one of it makes
    /// at most floor(since / attackSeconds) + 1 attacks in that span. At least 1; <see cref="int.MaxValue"/> when the cadence is not read, so the caller's own count stands. The vitals guard's derived rate counts these or the ones
    /// in melee reach, never every one of the kind within reach: in the Tusker Armory eight living Armored Tuskers stood within 40 m while two attacked her (docs/session.md section 140).
    /// </summary>
    /// <param name="attacks">Its attacks in this attack, hits and attacks that took nothing alike.</param>
    /// <param name="since">The seconds since its first attack in this attack.</param>
    /// <param name="attackSeconds">The mean seconds between two attacks of one of it.</param>
    public static int AttackersHeard(int attacks, double since, double attackSeconds)
    {
        if (!(attackSeconds > 0) || double.IsInfinity(attackSeconds))
        {
            return int.MaxValue;
        }

        var each = Math.Floor(Math.Max(0, since) / attackSeconds) + 1;
        return (int)Math.Max(1, Math.Ceiling(Math.Max(0, attacks) / each));
    }

    /// <summary>
    /// The ones of a kind that strikes only in melee on her: those within melee reach (<see cref="RunPast.MeleeReachMetres"/>: they can strike at once) or, when more, the fewest that make its attacks heard
    /// (<see cref="AttackersHeard"/>), never more than are within reach. The vitals guard's race and the retreat line from the attackers present both count a kind by it (docs/session.md sections 85 and 140).
    /// </summary>
    /// <param name="inReach">The living of it within reach.</param>
    /// <param name="inMelee">The living of it within melee reach.</param>
    /// <param name="attacks">Its attacks in this attack.</param>
    /// <param name="since">The seconds since its first attack in this attack.</param>
    /// <param name="attackSeconds">The mean seconds between two attacks of one of it.</param>
    public static int OnHer(int inReach, int inMelee, int attacks, double since, double attackSeconds) => Math.Min(inReach, Math.Max(inMelee, AttackersHeard(attacks, since, attackSeconds)));

    /// <summary>
    /// The retreat line's attackers present (<c>LiveFightLine.ReadAttackers</c>), each kind cut to the nearest of it on her (<see cref="OnHer"/>; the lower guid first at a tie): the threat board names a creature present when its
    /// kind's name was heard attacking, whether that one strikes or not (docs/session.md section 85). A kind with no read (<paramref name="heard"/> null) or one that strikes from afar keeps every one present. Returns how many
    /// were left out.
    /// </summary>
    /// <param name="present">The attackers present, cut in place.</param>
    /// <param name="heard">A kind's attacks in this attack by name: its attacks, the seconds since its first, the mean seconds between two attacks of one of it, and true when it strikes from afar; null when not read.</param>
    public static int KeepOnHer(List<PresentAttacker> present, Func<string, (int Attacks, double Since, double AttackSeconds, bool Afar)?> heard)
    {
        ArgumentNullException.ThrowIfNull(present);
        ArgumentNullException.ThrowIfNull(heard);
        var left = 0;
        foreach (var name in present.Select(p => p.Name).Distinct(StringComparer.Ordinal).ToArray())
        {
            if (heard(name) is not { Afar: false } kind)
            {
                continue;
            }

            var of = present.Where(p => string.Equals(p.Name, name, StringComparison.Ordinal)).OrderBy(p => p.Metres).ThenBy(p => p.Guid).ToArray();
            var keep = OnHer(of.Length, of.Count(p => p.Metres <= RunPast.MeleeReachMetres), kind.Attacks, kind.Since, kind.AttackSeconds);
            for (var i = keep; i < of.Length; i++)
            {
                present.Remove(of[i]);
                left++;
            }
        }

        return left;
    }

    /// <summary>The kind's damage a second on her.</summary>
    /// <param name="damage">Its hits' damage in the last <see cref="RecentHits.AverageSeconds"/> (the dead's share out).</param>
    /// <param name="since">The seconds since its first attack in this attack.</param>
    /// <param name="attacks">Its attacks in this attack.</param>
    /// <param name="derived">The derived rate of the ones of it on her (not read when <see cref="Whole"/>).</param>
    /// <param name="derivedRead">True when the derived rate was read (the kind's facts are known).</param>
    /// <param name="blend">Its hits over the window plus the derived rate for the part it was not heard in (0 when not read).</param>
    public static double Rate(double damage, double since, int attacks, double derived, bool derivedRead, out double blend)
    {
        var window = RecentHits.AverageSeconds;
        var whole = Whole(since, attacks, out _);
        var rate = whole ? damage / window : damage / Math.Max(NewKindSeconds, since);
        blend = 0;
        if (!whole && derivedRead)
        {
            blend = (damage / window) + (derived * (1 - Math.Clamp(since / window, 0, 1)));
            rate = Math.Max(derived, blend);
        }

        return rate;
    }
}
