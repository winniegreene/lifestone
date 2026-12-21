using System.Globalization;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;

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
    /// <summary>Apply the live hunt's target selection before ranking a dungeon for either combat model.</summary>
    public static SpotHer ForMap(HuntingGround ground, DungeonMap map, SpotHer her)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(her);
        return her with { HuntKinds = ForHunt(ground, map.Slots, her, RespawnCycle(map)) ?? new HashSet<uint>() };
    }

    internal static double RespawnCycle(DungeonMap map)
    {
        var delay = new Dictionary<uint, double?>();
        foreach (var generator in map.Generators)
        {
            delay.TryAdd(generator.Guid, generator.DelaySeconds);
        }

        return map.Slots.Select(s => s.DelaySeconds ?? delay.GetValueOrDefault(s.Generator)).OfType<double>().DefaultIfEmpty().Average();
    }

    // Generate the hunt from the current sheet and reachable spawns. Apply exclusions before
    // scoring so an inaccessible or forbidden high-XP creature cannot displace a real target.
    // A missing rating is different from a completed rating with no safe targets.
    internal static IReadOnlySet<uint>? ForHunt(HuntingGround ground, IReadOnlyList<MapSlot> slots, SpotHer her, double cycle)
    {
        var available = slots.Where(s => ground.IsWalkable(s.Cell) && ground.MayHunt(s.Wcid));
        // Simulate what the bot actually chooses. Sampling noise can otherwise
        // make one of two equal-XP variants disappear from its route entirely.
        var policy = her.TargetPolicy is { } live ? live with { Pace = her.Pace } : her;
        var kinds = KindsOf(available.Select(s => s.Wcid), policy);
        if (!kinds.Any(k => k.SecondsPerKill > 0 && k.DeathAlone is not null))
        {
            return null;
        }

        var roles = Choose(kinds, cycle, her.Pace.StandSecondsPerKill, her.DeathBar);
        var targets = roles.Where(r => r.Value.Target).Select(r => r.Key).ToHashSet();
        if (her.SimulatedFights is not null)
        {
            targets.RemoveWhere(id => !her.Kills.TryGetValue(id, out var kill) || !SpotRanking.IsTarget(kill, her.DeathBar));
        }

        return targets;
    }

    internal static IReadOnlySet<uint>? ForOutdoor(HuntingGround ground, SpotHer her)
    {
        if (ground.Outdoor is not { } outdoors)
        {
            return null;
        }

        // Outdoor encounters have no fixed spawn timers. Keep useful encounters along the walk.
        return outdoors.Creatures.Where(c => c.Level >= ground.LevelBand.Min && c.Level <= ground.LevelBand.Max
            && ground.MayHunt(c.Wcid) && her.Kills.TryGetValue(c.Wcid, out var kill)
            && kill.Xp > 0 && kill.SecondsPerKill > 0 && kill.RestSeconds(her.Pace.StandSecondsPerKill) is not null && SpotRanking.IsTarget(kill, her.DeathBar))
            .Select(c => c.Wcid).ToHashSet();
    }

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

        // Once sorted, removing the least productive kind changes only two totals.
        hunted.Sort((a, b) =>
        {
            var order = (a.Xp / (a.SecondsPerKill!.Value + standSeconds)).CompareTo(b.Xp / (b.SecondsPerKill!.Value + standSeconds));
            return order != 0 ? order : a.Wcid.CompareTo(b.Wcid);
        });
        double Rate(double xp, double busy) => busy <= 0 ? 0 : 3600.0 * xp / Math.Max(cycleSeconds, busy);
        var xp = hunted.Sum(k => k.Slots * k.Xp);
        var busy = hunted.Sum(k => k.Slots * (k.SecondsPerKill!.Value + standSeconds));
        var first = 0;
        while (first + 1 < hunted.Count)
        {
            var with = Rate(xp, busy);
            var worst = hunted[first];
            var nextXp = xp - (worst.Slots * worst.Xp);
            var nextBusy = busy - (worst.Slots * (worst.SecondsPerKill!.Value + standSeconds));
            var without = Rate(nextXp, nextBusy);
            if (without <= with + 1e-9)
            {
                break;
            }

            (xp, busy) = (nextXp, nextBusy);
            first++;
            roles[worst.Wcid] = (false, string.Create(CultureInfo.InvariantCulture, $"hunting it would lower her experience an hour: {with:N0} with it, {without:N0} without (RatedTargets, a respawn cycle of {cycleSeconds:0} s)"));
        }

        var kept = Rate(xp, busy);
        foreach (var k in hunted.Skip(first))
        {
            roles[k.Wcid] = (true, string.Create(CultureInfo.InvariantCulture, $"hunting it does not lower her experience an hour ({kept:N0} over the kinds hunted; {k.Xp:0} XP in {k.SecondsPerKill!.Value:0.#} s a kill; one alone a death chance of {k.DeathAlone!.Value * 100:0.###}%)"));
        }

        return roles;
    }

    /// <summary>The kinds of a ground's slots as <see cref="Choose"/> reads them: each kind's slots counted, and her kill of it as <paramref name="her"/> rates it (none for a kind she has no kill of).</summary>
    /// <param name="slotWcids">Each slot's kind, one entry a slot.</param>
    /// <param name="her">Her numbers on the kinds.</param>
    public static RatedTargetKind[] KindsOf(IEnumerable<uint> slotWcids, SpotHer her)
    {
        ArgumentNullException.ThrowIfNull(slotWcids);
        ArgumentNullException.ThrowIfNull(her);
        return [.. slotWcids.GroupBy(w => w).Select(g => her.Kills.TryGetValue(g.Key, out var kill)
            ? new RatedTargetKind(g.Key, g.Count(), kill.Xp, kill.Attackable ? kill.SecondsPerKill + kill.RestSeconds(her.Pace.StandSecondsPerKill) : null, kill.Death.Count > 0 ? kill.Death[0] : null)
            : new RatedTargetKind(g.Key, g.Count(), 0, null, null))];
    }

    /// <summary>
    /// Where a hand-written ground's own list and the rating's choice differ, one sentence a kind in wcid order: a kind the list fights that the rating would skip, and a kind the list avoids or does not name that the
    /// rating would hunt. Empty when they agree. Reads only: ruling 6's report-only step, before the lists go.
    /// </summary>
    /// <param name="ground">The ground and its list.</param>
    /// <param name="roles">The rating's roles (<see cref="Choose"/>).</param>
    /// <param name="nameOf">A kind's name.</param>
    public static IReadOnlyList<string> AgainstList(HuntingGround ground, IReadOnlyDictionary<uint, (bool Target, string Why)> roles, Func<uint, string> nameOf)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(nameOf);
        var differ = new List<string>();
        foreach (var (wcid, (target, why)) in roles.OrderBy(r => r.Key))
        {
            var listed = ground.RoleOf(wcid);
            if (listed == GroundRole.Target && !target)
            {
                differ.Add($"{nameOf(wcid)} ({wcid}): the list fights it, the rating would skip it: {why}");
            }
            else if (listed != GroundRole.Target && target)
            {
                differ.Add($"{nameOf(wcid)} ({wcid}): the list {(listed == GroundRole.Avoid ? "avoids it" : "does not name it")}, the rating would hunt it: {why}");
            }
        }

        return differ;
    }
}
