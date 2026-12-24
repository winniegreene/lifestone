using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// A fight on his stamina (docs/rating.md, "A swing"): his swings take it, the attacks on him do and his kits do, and his heartbeat gives some back. Once it is gone his swings have no power and nothing on him is evaded, but for the
/// share of the fight that his heartbeat still pays (<c>Creature_Vitals.VitalHeartBeat</c>, halved in a combat stance by <c>GetStanceMod</c>). Walked kill by kill in the order they fall; the sums are <see cref="GroupRating"/>'s.
/// </summary>
/// <param name="Seconds">Until the last of them falls and his swing is over; infinity when he cannot kill one without stamina.</param>
/// <param name="Loss">The mean health they take, each until it falls.</param>
/// <param name="Variance">Its variance.</param>
/// <param name="Third">Its third cumulant.</param>
/// <param name="GoneAt">The second his stamina is gone; infinity when it lasts.</param>
/// <param name="Left">What he has of it at the end.</param>
internal readonly record struct SwingFight(double Seconds, double Loss, double Variance, double Third, double GoneAt, double Left)
{
    /// <summary>The fight against <paramref name="members"/> from <paramref name="stamina"/>, while he heals up to <paramref name="healPerSecond"/> of what they take.</summary>
    public static SwingFight Walk(HerSheet him, ReadOnlySpan<GroupMember> members, ReadOnlySpan<int> order, double stamina, double healPerSecond)
    {
        ArgumentNullException.ThrowIfNull(him);
        var (rate, spent, variance, third, drain) = (0.0, 0.0, 0.0, 0.0, 0.0); // a second, of all that still stand
        foreach (var at in order)
        {
            ref readonly var m = ref members[at];
            var n = Math.Max(0, m.Count);
            (rate, spent, drain) = (rate + (n * m.Incoming.PerSecond), spent + (n * m.Incoming.SpentPerSecond), drain + (n * m.Incoming.StaminaPerSecond));
            (variance, third) = (variance + (n * m.Incoming.VariancePerSecond), third + (n * m.Incoming.ThirdPerSecond));
        }

        var (clock, left, gone) = (0.0, stamina, double.PositiveInfinity);
        var (loss, lossVariance, lossThird) = (0.0, 0.0, 0.0);
        foreach (var at in order)
        {
            ref readonly var m = ref members[at];
            var best = m.Rating.Best;
            for (var k = 0; k < m.Count; k++)
            {
                var takes = (best.StaminaPerKill / best.SecondsPerKill) + drain + (Math.Min(healPerSecond, rate) * RaceStamina.KitShare);
                var net = takes - him.StaminaRegen;
                var fresh = net * best.SecondsPerKill > left ? left / net : best.SecondsPerKill;
                var (seconds, taken) = (fresh, rate * fresh);
                left = Math.Clamp(left - (net * fresh), 0, him.StaminaMax);
                if (fresh < best.SecondsPerKill)
                {
                    gone = Math.Min(gone, clock + fresh);
                    var paid = him.StaminaRegen / takes; // under 1: he takes more than comes back
                    var pace = (paid / best.SecondsPerKill) + ((1 - paid) * best.SpentPerSecond / m.Rating.Health);
                    var tired = (1 - (fresh / best.SecondsPerKill)) / pace;
                    (seconds, taken) = (seconds + tired, taken + (tired * ((paid * rate) + ((1 - paid) * Math.Max(rate, spent)))));
                }

                // the hits spread as their mean grows; a kill's seconds spread with the strikes that miss, and all that stand hit him through them; a spawn holds what it rolled until it falls
                clock += seconds;
                var (more, longer, dies) = (rate > 0 ? taken / rate : seconds, seconds / best.SecondsPerKill, clock - best.AfterSeconds);
                var (one, after) = (m.Incoming, best.AfterSeconds);
                loss += taken - (one.PerSecond * after) + Math.Max(0, one.OpeningLoss);
                lossVariance += (variance * more) - (one.VariancePerSecond * after) + (best.SecondsVariance * longer * longer * rate * rate) + (one.SpawnVariance * dies * dies);
                lossThird += (third * more) - (one.ThirdPerSecond * after) + (best.SecondsThird * longer * longer * longer * rate * rate * rate) + (one.SpawnThird * dies * dies * dies);
                (rate, spent, drain) = (Math.Max(0, rate - one.PerSecond), Math.Max(0, spent - one.SpentPerSecond), Math.Max(0, drain - one.StaminaPerSecond));
                (variance, third) = (Math.Max(0, variance - one.VariancePerSecond), third - one.ThirdPerSecond);
            }
        }

        return new SwingFight(clock, loss, lossVariance, lossThird, gone, left);
    }

    /// <summary>The stamina side of the race at the fight's first moment, as his fight reads it (<see cref="RaceStamina"/>).</summary>
    public static RaceStamina Race(HerSheet him, ReadOnlySpan<GroupMember> members, double stamina)
    {
        ArgumentNullException.ThrowIfNull(him);
        var (kills, drain, spent, seconds) = (0.0, 0.0, 0.0, 0.0);
        foreach (var m in members)
        {
            var (n, best) = (Math.Max(0, m.Count), m.Rating.Best);
            (kills, drain, spent) = (kills + (n * best.StaminaPerKill), drain + (n * m.Incoming.StaminaPerSecond), spent + (n * m.Incoming.SpentPerSecond));
            seconds += n == 0 ? 0 : best.SpentPerSecond > 0 ? n * m.Rating.Health / best.SpentPerSecond : double.PositiveInfinity;
        }

        return new RaceStamina(stamina, him.StaminaMax, him.StaminaRegen, new StaminaCost(kills, drain, spent, seconds));
    }
}
