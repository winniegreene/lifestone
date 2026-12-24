using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// A fight on his stamina (docs/rating.md, "A swing"): his swings take it, the attacks on him do and his kits do, and his heartbeat gives some back. Once it is gone his swings have no power and nothing on him is evaded, but for the
/// share of the fight that his heartbeat still pays (<c>Creature_Vitals.VitalHeartBeat</c>, halved in a combat stance by <c>GetStanceMod</c>). Walked kill by kill in the order they fall; the sums are <see cref="GroupRating"/>'s.
/// <see cref="Walk"/> is the fight with no heal and <see cref="Healed"/> the one with his kits beside his swings.
/// </summary>
/// <param name="Seconds">Until the last of them falls and his swing is over; infinity when he cannot kill one without stamina.</param>
/// <param name="Loss">The mean health they take, each until it falls.</param>
/// <param name="Variance">Its variance.</param>
/// <param name="Third">Its third cumulant.</param>
/// <param name="Left">What he has of his stamina at the end.</param>
internal readonly record struct SwingFight(double Seconds, double Loss, double Variance, double Third, double Left)
{
    /// <summary>The heals of the fight, by the means.</summary>
    public double Heals { get; init; }

    /// <summary>The chance that his stamina runs out while what still stands would take the health he has.</summary>
    public double RunsOut { get; init; }

    /// <summary>ACE counts stamina in whole points: a mean lack under a thousandth of one is none.</summary>
    private const double LeastLack = 0.001;

    /// <summary>The most kills a fight is laid out for on the stack; a longer one is laid out on the heap.</summary>
    private const int MostOnStack = 64;

    /// <summary>What all that still stand do to him a second: the health they take, that they take once his stamina is gone, its variance and third cumulant, and the stamina their attacks take.</summary>
    private struct Standing
    {
        public double Rate, Spent, Variance, Third, Drain;

        public Standing(ReadOnlySpan<GroupMember> members)
        {
            foreach (var m in members)
            {
                var n = GroupRating.Shut(in m) ? 0 : Math.Max(0, m.Count);
                (Rate, Spent, Drain) = (Rate + (n * m.Incoming.PerSecond), Spent + (n * m.Incoming.SpentPerSecond), Drain + (n * m.Incoming.StaminaPerSecond));
                (Variance, Third) = (Variance + (n * m.Incoming.VariancePerSecond), Third + (n * m.Incoming.ThirdPerSecond));
            }
        }

        public void Falls(in Incoming one)
        {
            (Rate, Spent, Drain) = (Math.Max(0, Rate - one.PerSecond), Math.Max(0, Spent - one.SpentPerSecond), Math.Max(0, Drain - one.StaminaPerSecond));
            (Variance, Third) = (Math.Max(0, Variance - one.VariancePerSecond), Third - one.ThirdPerSecond);
        }

        /// <summary>
        /// A whole kill with no stamina left: its seconds, and the health they take. The few points of a heartbeat keep his defences up until they are taken, but a swing they pay for finds none left at its strike, so he swings
        /// without power unless they pay for most of them.
        /// </summary>
        public readonly (double Seconds, double Loss) Tired(in GroupMember m, double regen)
        {
            var best = m.Rating.Best;
            var paid = Math.Min(1, regen / ((best.StaminaPerKill / best.SecondsPerKill) + Drain));
            var seconds = 1 / Math.Max(paid / best.SecondsPerKill, best.SpentPerSecond / m.Rating.Health);
            var perSecond = (paid * Rate) + ((1 - paid) * Math.Max(Rate, Spent));
            return (seconds, perSecond > 0 ? seconds * perSecond : 0);
        }
    }

    /// <summary>The fight against <paramref name="members"/> from <paramref name="stamina"/> with no heal: what he lacks of it makes it longer and dearer.</summary>
    public static SwingFight Walk(HerSheet him, ReadOnlySpan<GroupMember> members, ReadOnlySpan<int> order, double stamina)
    {
        ArgumentNullException.ThrowIfNull(him);
        var on = new Standing(members);

        // what the swings and the attacks take of his stamina spreads with the seconds of the kills, as the loss does, so what he lacks is the mean of the part over what he has (TailMath.Excess)
        var (fight, left) = (default(Sums), stamina); // left: by the means, under 0 past the end of it
        var (used, shared, lacked, dearer) = (0.0, 0.0, 0.0, 0.0); // the variance of what is used, its covariance with the loss, the mean he lacks and the loss that adds
        foreach (var at in order)
        {
            ref readonly var m = ref members[at];
            var best = m.Rating.Best;
            for (var k = 0; k < m.Count && !GroupRating.Shut(in m); k++)
            {
                var each = best.SecondsPerKill;
                var net = (best.StaminaPerKill / each) + on.Drain - him.StaminaRegen;
                left = Math.Min(left - (net * each), him.StaminaMax);
                used += net * net * best.SecondsVariance;
                shared += on.Rate * Math.Max(0, net) * best.SecondsVariance;
                var lacks = Math.Max(lacked, TailMath.Excess(-left, used).Mean);
                var tiredShare = net > 0 && lacks - lacked > LeastLack ? Math.Min(1, (lacks - lacked) / (net * each)) : 0; // of the kill, swung with none left
                lacked = lacks;
                var (seconds, taken) = (each, on.Rate * each);
                if (tiredShare > 0)
                {
                    var tired = on.Tired(in m, him.StaminaRegen);
                    (seconds, taken) = (((1 - tiredShare) * each) + (tiredShare * tired.Seconds), ((1 - tiredShare) * taken) + (tiredShare * tired.Loss));
                    dearer += taken - (on.Rate * each);
                }

                fight.Kill(in m, in on, seconds, taken);
                on.Falls(m.Incoming);
            }
        }

        if (dearer > 0 && double.IsFinite(dearer))
        {
            var (each, over) = (dearer / lacked, TailMath.Excess(-left, used)); // each point he lacks costs him this much health
            fight.Variance += (each * each * over.Variance) + (2 * each * over.Chance * shared);
            fight.Third += each * each * each * over.Third;
        }

        return new SwingFight(fight.Clock, fight.Loss, fight.Variance, fight.Third, Math.Max(0, left));
    }

    /// <summary>
    /// The fight with <paramref name="heal"/> beside his swings, one that gives him more than all of them take. What it takes beyond <paramref name="spare"/>, the health he starts with over his safe line, he heals back: in those seconds every one that stands attacks and none
    /// falls, and a kit takes its share of his stamina. The sums are of a fight that his stamina lasts. <see cref="RunsOut"/> is the chance that it does not: a kit gives nothing without it, so it is held against what the rest of
    /// the fight takes of <paramref name="health"/>, what he has in the middle of such a fight.
    /// </summary>
    public static SwingFight Healed(HerSheet him, ReadOnlySpan<GroupMember> members, ReadOnlySpan<int> order, double stamina, in HealLine heal, double spare, double health)
    {
        ArgumentNullException.ThrowIfNull(him);
        var on = new Standing(members);
        var count = 0;
        foreach (var m in members)
        {
            count += GroupRating.Shut(in m) ? 0 : Math.Max(0, m.Count);
        }

        Span<Spending> kills = count <= MostOnStack ? stackalloc Spending[count] : new Spending[count];
        var (fight, uses, used, spread, taken, at) = (default(Sums), 0.0, 0.0, 0.0, 0.0, 0);
        foreach (var m in members)
        {
            taken += GroupRating.Shut(in m) ? 0 : Math.Max(0, m.Count) * Math.Max(0, m.Incoming.OpeningLoss);
        }

        foreach (var kind in order)
        {
            ref readonly var m = ref members[kind];
            var best = m.Rating.Best;
            for (var k = 0; k < m.Count && !GroupRating.Shut(in m); k++)
            {
                var (each, rate) = (best.SecondsPerKill, on.Rate - him.HealthRegen);
                var needed = Math.Max(0, taken + (rate * each) - spare) - Math.Max(0, taken - spare);
                taken += rate * each;
                var perHealth = 1 / (heal.PerSecond - rate); // the seconds of healing that a point he has lost costs
                var healing = needed * perHealth;
                var staminaPerSecond = on.Drain - him.StaminaRegen + (heal.PerSecond * RaceStamina.KitShare);
                var takes = best.StaminaPerKill + ((on.Drain - him.StaminaRegen) * each) + (staminaPerSecond * healing);
                fight.Kill(in m, in on, each, on.Rate * each);
                uses += healing / heal.CastSeconds;
                var spawns = healing > 0 ? m.Incoming.SpawnVariance * (fight.Clock + (uses * heal.CastSeconds)) * (fight.Clock + (uses * heal.CastSeconds)) : 0;
                var takesSpread = (takes / each * (takes / each) * best.SecondsVariance) + (staminaPerSecond * perHealth * (staminaPerSecond * perHealth) * ((on.Variance * (each + healing)) + spawns));
                kills[at++] = new Spending(used, spread, takes, takesSpread, on.Tired(in m, him.StaminaRegen).Loss);
                (used, spread) = (used + takes, spread + takesSpread);
                on.Falls(m.Incoming);
            }
        }

        // from the end: the last moment at which the rest of the fight, fought without stamina, takes the health he has
        var (without, runsOut) = (0.0, 0.0);
        for (var k = count - 1; k >= 0; k--)
        {
            var kill = kills[k];
            if (without + kill.Tired >= health)
            {
                var left = double.IsFinite(kill.Tired) ? (health - without) / kill.Tired : 0;
                runsOut = TailMath.Excess(kill.Used + ((1 - left) * kill.Takes) - stamina, kill.Spread + ((1 - left) * kill.TakesSpread)).Chance;
                break;
            }

            without += kill.Tired;
        }

        return new SwingFight(fight.Clock, fight.Loss, fight.Variance, fight.Third, Math.Clamp(stamina - used, 0, him.StaminaMax)) { Heals = uses, RunsOut = runsOut };
    }

    /// <summary>What a kill of a healed fight takes of his stamina, after what the kills before it took, with the variance of both; and the health it takes with none left.</summary>
    private readonly record struct Spending(double Used, double Spread, double Takes, double TakesSpread, double Tired);

    /// <summary>The sums of a fight, kill by kill.</summary>
    private struct Sums
    {
        public double Clock, Loss, Variance, Third;

        /// <summary>
        /// One more kill, in which all that stand take <paramref name="taken"/>. The hits spread as their mean grows; a kill's seconds spread with the strikes that miss, and all that stand hit him through them; a spawn holds what
        /// it rolled until it falls.
        /// </summary>
        public void Kill(in GroupMember m, in Standing on, double seconds, double taken)
        {
            Clock += seconds;
            var (best, one) = (m.Rating.Best, m.Incoming);
            var (rate, after) = (on.Rate, best.AfterSeconds);
            var (more, dies) = (rate > 0 ? taken / rate : seconds, Clock - after);
            Loss += taken - (one.PerSecond * after) + Math.Max(0, one.OpeningLoss);
            Variance += (on.Variance * more) - (one.VariancePerSecond * after) + (best.SecondsVariance * rate * rate) + (one.SpawnVariance * dies * dies);
            Third += (on.Third * more) - (one.ThirdPerSecond * after) + (best.SecondsThird * rate * rate * rate) + (one.SpawnThird * dies * dies * dies);
        }
    }

    /// <summary>The stamina side of the race at the fight's first moment, as his fight reads it (<see cref="RaceStamina"/>).</summary>
    public static RaceStamina Race(HerSheet him, ReadOnlySpan<GroupMember> members, double stamina)
    {
        ArgumentNullException.ThrowIfNull(him);
        var (kills, drain, spent, seconds) = (0.0, 0.0, 0.0, 0.0);
        foreach (var m in members)
        {
            var (n, best) = (GroupRating.Shut(in m) ? 0 : Math.Max(0, m.Count), m.Rating.Best);
            (kills, drain, spent) = (kills + (n * best.StaminaPerKill), drain + (n * m.Incoming.StaminaPerSecond), spent + (n * m.Incoming.SpentPerSecond));
            seconds += n == 0 ? 0 : best.SpentPerSecond > 0 ? n * m.Rating.Health / best.SpentPerSecond : double.PositiveInfinity;
        }

        return new RaceStamina(stamina, him.StaminaMax, him.StaminaRegen, new StaminaCost(kills, drain, spent, seconds));
    }
}
