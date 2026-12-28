namespace Lifestone.Client.Session.Quests;

/// <summary>What <see cref="RollWorth.Best"/> chose.</summary>
/// <param name="Ranks">The ranks bought over those held, 0 when none is worth its price.</param>
/// <param name="Skill">The skill at the roll with them.</param>
/// <param name="Chance">ACE's chance there.</param>
/// <param name="Price">What the ranks cost, in experience.</param>
/// <param name="Lost">What the lost rolls cost on average, in experience.</param>
public sealed record RollWorthPick(int Ranks, uint Skill, double Chance, long Price, double Lost);

/// <summary>
/// The skill worth buying before a roll that burns what it is made of (docs/session.md section 131). A rank is paid once. A lost roll costs the experience the character would have earned while the materials are gathered again, and
/// on average (1 - p) / p rolls are lost before one succeeds at ACE's chance p (<see cref="RecipeChance"/>). The best skill has the least of both together. Pure.
/// </summary>
public static class RollWorth
{
    /// <summary>The best skill for a roll, or null when nothing says what a lost one costs.</summary>
    /// <param name="xpList">The XpTable's cumulative list of the skill's class (trained or specialised).</param>
    /// <param name="ranks">The ranks held.</param>
    /// <param name="current">The skill at the roll with those ranks.</param>
    /// <param name="difficulty">The recipe's difficulty.</param>
    /// <param name="again">The experience a lost roll costs, above 0.</param>
    public static RollWorthPick? Best(IReadOnlyList<uint> xpList, int ranks, uint current, uint difficulty, double again)
    {
        ArgumentNullException.ThrowIfNull(xpList);
        if (!(again > 0) || !double.IsFinite(again) || ranks < 0 || ranks >= xpList.Count)
        {
            return null;
        }

        RollWorthPick? best = null;
        for (var n = 0; ranks + n < xpList.Count; n++)
        {
            var chance = RecipeChance.Of(current + (uint)n, difficulty);
            var pick = new RollWorthPick(n, current + (uint)n, chance, (long)xpList[ranks + n] - xpList[ranks], again * (1 - chance) / chance);
            if (best is null || pick.Price + pick.Lost < best.Price + best.Lost)
            {
                best = pick;
            }
        }

        return best;
    }
}
