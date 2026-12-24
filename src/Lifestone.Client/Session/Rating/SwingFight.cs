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
/// <param name="GoneAt">The second his stamina is gone by the means; infinity when it lasts.</param>
/// <param name="Left">What he has of it at the end.</param>
internal readonly record struct SwingFight(double Seconds, double Loss, double Variance, double Third, double GoneAt, double Left)
{
    /// <summary>ACE counts stamina in whole points: a mean lack under a thousandth of one is none.</summary>
    private const double LeastLack = 0.001;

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

        // what the swings and the attacks take of his stamina spreads with the seconds of the kills, as the loss does, so what he lacks is the mean of the part over what he has (TailMath.Excess)
        var (clock, left, gone) = (0.0, stamina, double.PositiveInfinity); // left: by the means, under 0 past the end of it
        var (loss, lossVariance, lossThird) = (0.0, 0.0, 0.0);
        var (used, shared, lacked, dearer) = (0.0, 0.0, 0.0, 0.0); // the variance of what is used, its covariance with the loss, the mean he lacks and the loss that adds
        foreach (var at in order)
        {
            ref readonly var m = ref members[at];
            var best = m.Rating.Best;
            for (var k = 0; k < m.Count; k++)
            {
                var each = best.SecondsPerKill;
                var takes = (best.StaminaPerKill / each) + drain + (Math.Min(healPerSecond, rate) * RaceStamina.KitShare);
                var net = takes - him.StaminaRegen;
                gone = net * each > left ? Math.Min(gone, clock + (Math.Max(0, left) / net)) : gone;
                left = Math.Min(left - (net * each), him.StaminaMax);
                used += net * net * best.SecondsVariance;
                shared += rate * Math.Max(0, net) * best.SecondsVariance;
                var lacks = Math.Max(lacked, TailMath.Excess(-left, used).Mean);
                var tiredShare = net > 0 && lacks - lacked > LeastLack ? Math.Min(1, (lacks - lacked) / (net * each)) : 0; // of the kill, swung with none left
                lacked = lacks;
                var (seconds, taken) = (each, rate * each);
                if (tiredShare > 0)
                {
                    // the few points of a heartbeat keep his defences up until they are taken, but a swing they pay for finds none left at its strike, so he swings without power unless they pay for most of them
                    var paid = him.StaminaRegen / takes;
                    var tired = tiredShare / Math.Max(paid / each, best.SpentPerSecond / m.Rating.Health);
                    seconds = ((1 - tiredShare) * each) + tired;
                    taken = (rate * (1 - tiredShare) * each) + (tired * ((paid * rate) + ((1 - paid) * Math.Max(rate, spent))));
                    dearer += taken - (rate * each);
                }

                // the hits spread as their mean grows; a kill's seconds spread with the strikes that miss, and all that stand hit him through them; a spawn holds what it rolled until it falls
                clock += seconds;
                var (more, dies) = (rate > 0 ? taken / rate : seconds, clock - best.AfterSeconds);
                var (one, after) = (m.Incoming, best.AfterSeconds);
                loss += taken - (one.PerSecond * after) + Math.Max(0, one.OpeningLoss);
                lossVariance += (variance * more) - (one.VariancePerSecond * after) + (best.SecondsVariance * rate * rate) + (one.SpawnVariance * dies * dies);
                lossThird += (third * more) - (one.ThirdPerSecond * after) + (best.SecondsThird * rate * rate * rate) + (one.SpawnThird * dies * dies * dies);
                (rate, spent, drain) = (Math.Max(0, rate - one.PerSecond), Math.Max(0, spent - one.SpentPerSecond), Math.Max(0, drain - one.StaminaPerSecond));
                (variance, third) = (Math.Max(0, variance - one.VariancePerSecond), third - one.ThirdPerSecond);
            }
        }

        if (dearer > 0 && double.IsFinite(dearer))
        {
            var (each, over) = (dearer / lacked, TailMath.Excess(-left, used)); // each point he lacks costs him this much health
            lossVariance += (each * each * over.Variance) + (2 * each * over.Chance * shared);
            lossThird += each * each * each * over.Third;
        }

        return new SwingFight(clock, loss, lossVariance, lossThird, gone, Math.Max(0, left));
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
