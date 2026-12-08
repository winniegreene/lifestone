namespace Lifestone.FightSim;

/// <summary>One attack of a sample as the live log would show it.</summary>
/// <param name="Fight">Which sampled fight it belongs to.</param>
/// <param name="Seconds">When it struck, from that fight's start.</param>
/// <param name="Line">Whether the log prints a damage line for it: a physical attack that struck (for 0 too), or a spell's damage.</param>
/// <param name="Damage">The health she loses.</param>
internal readonly record struct LoggedBlow(int Fight, double Seconds, bool Line, int Damage);

/// <summary>A creature's damage on her read the way Dora's measure reads a live log (docs/fight-sim.md, "Damage on her as the measure reads it").</summary>
internal static class MeasuredDamage
{
    /// <summary>
    /// In each fight, from its first damage line to that line plus each span, the damage after the line; summed over every fight and span, over the seconds. A pair whose span runs past
    /// <paramref name="fightSeconds"/> is left out; a fight with no damage line gives none, as a live kill with no hit gives no span.
    /// </summary>
    /// <param name="blows">The sample's attacks.</param>
    /// <param name="fightSeconds">How long each sampled fight ran.</param>
    /// <param name="spans">The live spans, seconds.</param>
    /// <returns>The health a second, the fight-and-span pairs read, and the pairs left out.</returns>
    public static (double PerSecond, int Pairs, int LeftOut) Read(IEnumerable<LoggedBlow> blows, double fightSeconds, IReadOnlyList<double> spans)
    {
        double dealt = 0, seconds = 0;
        var (pairs, leftOut) = (0, 0);
        foreach (var fight in blows.GroupBy(b => b.Fight))
        {
            var lines = fight.Where(b => b.Line).ToList();
            if (lines.Count == 0)
            {
                continue;
            }

            var start = lines.Min(b => b.Seconds);
            var after = fight.Where(b => b.Seconds > start).OrderBy(b => b.Seconds).ToList();
            foreach (var span in spans)
            {
                if (start + span > fightSeconds)
                {
                    leftOut++;
                    continue;
                }

                dealt += after.TakeWhile(b => b.Seconds <= start + span).Sum(b => (double)b.Damage);
                seconds += span;
                pairs++;
            }
        }

        return (seconds > 0 ? dealt / seconds : 0, pairs, leftOut);
    }
}
