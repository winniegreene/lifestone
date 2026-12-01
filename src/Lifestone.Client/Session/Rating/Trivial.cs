namespace Lifestone.Client.Session.Rating;

/// <summary>Why a creature is never trivial, whatever it does to her (m6-plan.md D146, ruling 1).</summary>
[Flags]
public enum NeverTrivial
{
    None = 0,

    /// <summary>It stands in her way.</summary>
    Blocker = 1,

    /// <summary>The brief hunts it.</summary>
    Hunted = 2,
}

/// <summary>What <see cref="Trivial.Judge(uint, double, double, double?, NeverTrivial)"/> answers.</summary>
/// <param name="IsTrivial">True when the damage stays under the cutoff and nothing forbids it. Always false when the caller gave no cutoff.</param>
/// <param name="Damage">The damage over the exposure with every hit that lands at the p95 size; on a walk, the fight at its goal is in it.</param>
/// <param name="Share">That damage as a share of her maximum health: the number the cutoff is compared with, and the one the accuracy report tabulates.</param>
/// <param name="Reason">Which rule decided.</param>
public readonly record struct TrivialVerdict(bool IsTrivial, double Damage, double Share, string Reason);

/// <summary>
/// The owner's trivial test (m6-plan.md D146, ruling 1; docs/rating.md, "Trivial"): a creature or a group is trivial when its damage on her, every hit that lands taken at the p95 size, stays under a cutoff share of her
/// maximum health. On a walk (<see cref="OnWalk"/>) that is the damage until she has outrun it; one still on her when she arrives is judged as the fight she then has at the goal. A blocker or a hunted creature is never
/// trivial.
/// </summary>
public static class Trivial
{
    /// <summary>
    /// The cutoff: 5 % of her maximum health. The owner, 2026-11-30, from the history table of <c>cache/rating/trivial-history-20261130T214444Z.md</c> (docs/rating.md section 9): 158 of 487 walk fights run past,
    /// 1,708 s saved, 6 exceptions, 0 retreats.
    /// </summary>
    public const double DefaultShare = 0.05;

    public const string Blocked = "never trivial: it blocks her way";

    public const string Hunted = "never trivial: the brief hunts it";

    public const string Under = "trivial: the damage at the p95 hit stays under the cutoff";

    public const string Over = "not trivial: the damage at the p95 hit reaches the cutoff";

    public const string GoalUnder = "trivial: the walk's damage and the fight at its goal with what is still on her, at the p95 hit, stay under the cutoff";

    public const string GoalOver = "not trivial: the walk's damage and the fight at its goal with what is still on her, at the p95 hit, reach the cutoff";

    public const string GoalLost = "not trivial: the fight at the walk's goal with what is still on her is not won";

    /// <summary>The caller gave no cutoff: the share is reported and nothing is trivial.</summary>
    public const string NotAsked = "not judged: no cutoff was given, and the share is only reported";

    /// <summary>One creature over <paramref name="exposureSeconds"/> of a fight. A walk asks <see cref="OnWalk"/>.</summary>
    public static TrivialVerdict Judge(HerSheet her, in Incoming creature, double exposureSeconds, double? cutoffShare, NeverTrivial never = NeverTrivial.None)
    {
        ArgumentNullException.ThrowIfNull(her);
        return Judge(her.HealthMax, creature.AtP95PerSecond, exposureSeconds, cutoffShare, never);
    }

    /// <summary>A group over <paramref name="exposureSeconds"/> of a fight: its members' damage at their own p95 hits together. A walk asks <see cref="OnWalk"/>.</summary>
    public static TrivialVerdict Judge(HerSheet her, ReadOnlySpan<GroupMember> group, double exposureSeconds, double? cutoffShare, NeverTrivial never = NeverTrivial.None)
    {
        ArgumentNullException.ThrowIfNull(her);
        var perSecond = 0.0;
        foreach (var member in group)
        {
            perSecond += Math.Max(0, member.Count) * member.Incoming.AtP95PerSecond;
        }

        return Judge(her.HealthMax, perSecond, exposureSeconds, cutoffShare, never);
    }

    /// <summary>The rule on plain numbers.</summary>
    /// <param name="healthMax">Her maximum health.</param>
    /// <param name="atP95PerSecond">The hits that land a second times the p95 hit (<see cref="Incoming.AtP95PerSecond"/>).</param>
    /// <param name="exposureSeconds">The seconds it is on her.</param>
    /// <param name="cutoffShare">The cutoff as a share of her maximum health (<see cref="RatingOptions.TrivialShare"/>), or null: the share is only reported.</param>
    /// <param name="never">What forbids the verdict.</param>
    public static TrivialVerdict Judge(uint healthMax, double atP95PerSecond, double exposureSeconds, double? cutoffShare, NeverTrivial never)
    {
        // nothing a second over a fight that never ends is nothing, not 0 x infinity
        var rate = Math.Max(0, atP95PerSecond);
        return OfDamage(healthMax, rate > 0 ? rate * Math.Max(0, exposureSeconds) : 0, cutoffShare, never, Under, Over);
    }

    private static TrivialVerdict OfDamage(uint healthMax, double damage, double? cutoffShare, NeverTrivial never, string under, string over)
    {
        var share = healthMax == 0 ? double.PositiveInfinity : damage / healthMax;
        if ((never & NeverTrivial.Blocker) != 0)
        {
            return new TrivialVerdict(false, damage, share, Blocked);
        }

        if ((never & NeverTrivial.Hunted) != 0)
        {
            return new TrivialVerdict(false, damage, share, Hunted);
        }

        if (cutoffShare is not { } cutoff)
        {
            return new TrivialVerdict(false, damage, share, NotAsked);
        }

        return share < cutoff ? new TrivialVerdict(true, damage, share, under) : new TrivialVerdict(false, damage, share, over);
    }

    /// <summary>
    /// The walk's judge (the owner, 2026-11-30; docs/rating.md section 5). Each creature on her hits her at its p95 size until she has outrun it (<see cref="ExposureSeconds"/>). One still on her when she arrives
    /// (<see cref="StillOnHerAtArrival"/>) is judged as the fight she then has: <see cref="GroupRating.AtGoal"/> rates those followers together with what stands at the goal, from what the walk leaves of her, and that
    /// fight's damage at the p95 hit over its seconds is added. They are trivial only when the sum stays under the cutoff and that fight is won.
    /// </summary>
    /// <param name="her">Her sheet.</param>
    /// <param name="onHer">The creatures on her now.</param>
    /// <param name="atGoal">What is known to stand at the walk's goal; fought only when a creature of <paramref name="onHer"/> arrives with her.</param>
    /// <param name="walkSeconds">The seconds of the walk still ahead.</param>
    /// <param name="now">Her vitals now and her retreat line.</param>
    /// <param name="deathBar">The bar of <see cref="GroupRating.Of"/>.</param>
    /// <param name="cutoffShare">The cutoff as a share of her maximum health, or null: the share is only reported.</param>
    /// <param name="never">What forbids the verdict.</param>
    /// <param name="goalFight">The fight at the goal; the empty fight when nothing arrives with her.</param>
    public static TrivialVerdict OnWalk(
        HerSheet her,
        ReadOnlySpan<GroupMember> onHer,
        ReadOnlySpan<GroupMember> atGoal,
        double walkSeconds,
        FightStart now,
        double deathBar,
        double? cutoffShare,
        NeverTrivial never,
        out GroupRating goalFight)
    {
        ArgumentNullException.ThrowIfNull(her);
        var onTheWalk = 0.0;
        foreach (var member in onHer)
        {
            var rate = Math.Max(0, member.Count) * Math.Max(0, member.Incoming.AtP95PerSecond);
            onTheWalk += rate > 0 ? rate * ExposureSeconds(walkSeconds, member.Incoming, her.RunSpeed) : 0;
        }

        goalFight = GroupRating.AtGoal(her, onHer, atGoal, now, walkSeconds, deathBar, out var arriving);
        if (arriving == 0)
        {
            return OfDamage(her.HealthMax, onTheWalk, cutoffShare, never, Under, Over);
        }

        var verdict = OfDamage(her.HealthMax, onTheWalk + goalFight.Trivial.Damage, cutoffShare, never, GoalUnder, GoalOver);
        return verdict.IsTrivial && !goalFight.Won ? verdict with { IsTrivial = false, Reason = GoalLost } : verdict;
    }

    /// <summary>
    /// The seconds of a walk with <paramref name="walkSeconds"/> left that a creature is on her: all of them when it keeps her pace or its pace is not known (the safe side); else until she has opened its wake reach at the
    /// difference of their speeds, when that is sooner. One on her for all of them is on her at the goal too (<see cref="StillOnHerAtArrival"/>).
    /// </summary>
    public static double ExposureSeconds(double walkSeconds, in Incoming creature, double? herSpeed)
    {
        walkSeconds = Math.Max(0, walkSeconds);
        return herSpeed is { } speed && creature.PaceMetresPerSecond is { } pace && creature.KeepsPace(speed) == false && speed > pace
            ? Math.Min(walkSeconds, creature.WakeMetres / (speed - pace))
            : walkSeconds;
    }

    /// <summary>True when the walk ends before she has outrun the creature: it keeps her pace, its pace is not known, or the goal is nearer than the run that opens its wake reach. Its exposure does not end at arrival.</summary>
    public static bool StillOnHerAtArrival(double walkSeconds, in Incoming creature, double? herSpeed) => ExposureSeconds(walkSeconds, creature, herSpeed) >= Math.Max(0, walkSeconds);
}
