using System.Globalization;

namespace Lifestone.Client.Session.Rating;

/// <summary>What a blend does with the rating's inputs (docs/rating.md section 10).</summary>
public enum CalibrationMode
{
    /// <summary>The rating's inputs are the derived ones, and nothing is logged.</summary>
    Off,

    /// <summary>Every blend is logged as what it would change; the rating's inputs stay the derived ones.</summary>
    Report,

    /// <summary>A blend with enough samples replaces the derived input.</summary>
    Apply,
}

/// <summary>A value measured in play.</summary>
/// <param name="Mean">The measured mean.</param>
/// <param name="StandardError">The standard error of that mean, in its own unit.</param>
/// <param name="Samples">The samples behind it: casts for a share or a cycle, hits for a damage rate.</param>
public readonly record struct Measured(double Mean, double StandardError, int Samples)
{
    /// <summary>
    /// The share of her bolts that land on a kind, from <see cref="Vitals.KillRate.Of"/>'s counts. The mean is <see cref="Vitals.KillRate.LandShare"/>'s (the derived chance leads with the weight of one bolt); the error is a
    /// share's, the square root of <c>p (1 - p) / n</c>.
    /// </summary>
    public static Measured Share(int landed, int resisted, double derived)
    {
        var n = Math.Max(0, landed) + Math.Max(0, resisted);
        var p = (Math.Max(0, landed) + Math.Clamp(derived, 0, 1)) / (n + 1.0);
        return new Measured(p, n > 0 ? Math.Sqrt(p * (1 - p) / n) : double.PositiveInfinity, n);
    }

    /// <summary>A mean of <paramref name="count"/> samples from their sum and their sum of squares: her cast cycles. The error is the samples' own spread over the square root of their count.</summary>
    public static Measured OfSamples(int count, double sum, double sumOfSquares)
    {
        if (count < 2)
        {
            return new Measured(count == 1 ? sum : 0, double.PositiveInfinity, Math.Max(0, count));
        }

        var mean = sum / count;
        var variance = Math.Max(0, (sumOfSquares - (count * mean * mean)) / (count - 1));
        return new Measured(mean, Math.Sqrt(variance / count), count);
    }

    /// <summary>
    /// A kind's damage a second on her from what the threat board keeps of it: its hits, their damage, the biggest of them, and the seconds it was on her. The hits land as they come (a compound Poisson sum), so the
    /// variance of the damage is the hits times their mean square. The board keeps no squares; a hit between 0 and the biggest has a mean square of at most the mean times the biggest (the Bhatia-Davis bound), so the error
    /// here is an upper bound: the square root of <c>hits x mean x biggest</c> over the seconds.
    /// </summary>
    public static Measured Rate(int hits, double damage, double biggestHit, double seconds)
    {
        if (hits <= 0 || !(seconds > 0) || !(damage > 0))
        {
            return new Measured(0, double.PositiveInfinity, Math.Max(0, hits));
        }

        var mean = damage / hits;
        return new Measured(damage / seconds, Math.Sqrt(hits * mean * Math.Max(mean, biggestHit)) / seconds, hits);
    }
}

/// <summary>One input of the rating beside its measure in play (<see cref="Calibration"/>).</summary>
/// <param name="What">The input, for the log: "land share on Armored Tusker".</param>
/// <param name="Derived">The rating's own value.</param>
/// <param name="Measure">The measured one.</param>
/// <param name="Needed">The samples the measure needs before it may change the input (<see cref="Calibration.Needed"/>).</param>
/// <param name="Blended">The two weighted by their errors; equal to <paramref name="Derived"/> while the samples are fewer than <paramref name="Needed"/>.</param>
public readonly record struct Blend(string What, double Derived, Measured Measure, int Needed, double Blended)
{
    /// <summary>True when the measure holds the samples it needs.</summary>
    public bool Enough => Measure.Samples >= Needed;

    /// <summary>The value the rating reads under <paramref name="mode"/>: the blend only when it is applied and has its samples.</summary>
    public double Value(CalibrationMode mode) => mode == CalibrationMode.Apply && Enough ? Blended : Derived;

    /// <summary>The value under <paramref name="mode"/>, with the blend's line to <paramref name="log"/> unless the mode is off. Ask where a rating is built, not every frame.</summary>
    public double Use(CalibrationMode mode, Action<string>? log)
    {
        if (mode != CalibrationMode.Off)
        {
            log?.Invoke(Line(mode));
        }

        return Value(mode);
    }

    /// <summary>The log line: the sample count, both values, and what the mode does with them.</summary>
    public string Line(CalibrationMode mode)
    {
        var does = !Enough ? "keeps the derived value"
            : mode == CalibrationMode.Apply ? string.Create(CultureInfo.InvariantCulture, $"uses {Blended:0.####}")
            : string.Create(CultureInfo.InvariantCulture, $"would use {Blended:0.####} (report only)");
        return string.Create(CultureInfo.InvariantCulture, $"calibration: {What}: derived {Derived:0.####}, measured {Measure.Mean:0.####} +/- {Measure.StandardError:0.####} over {Measure.Samples} samples of {Needed} needed; {does}");
    }
}

/// <summary>
/// The rating's calibration in play (docs/rating.md, "Calibration in play"): her measured land share, her measured cast cycle and each kind's measured damage on her, each blended into the derived input once it has enough
/// samples, with the derived value until then. Plain numbers in and out; the caller logs each blend (<see cref="Blend.Use"/>). An extra outside the owner's bar, which is judged with it off.
/// </summary>
public static class Calibration
{
    /// <summary>The fewest samples any measure counts with: the owner's bar reads live play only for kinds fought at least 20 times (m6-plan.md D146, ruling 8).</summary>
    public const int MinSamples = 20;

    /// <summary>The rating's own error on her land chance: L1's median against the simulator (docs/rating.md section 8, <c>rate-check</c> of 2026-11-30 18:16 UTC, "her land chance", 2,319 kinds).</summary>
    public const double LandError = 0.006;

    /// <summary>The rating's own error on the seconds a kill, which her cast cycle scales one to one: L1's median (the same run, "seconds a kill, the same spell with no opener", 1,558 kinds).</summary>
    public const double CycleError = 0.008;

    /// <summary>The rating's own error on a kind's damage a second on her: L1's median (the same run, "health a second with one on her", 36 kinds sampled).</summary>
    public const double DamageError = 0.104;

    public const string ZeroIncomingTodo = "TODO(rating-calibrate-zero-incoming): the rating reads no damage from a kind that is measured hitting her; a rate of nothing cannot be scaled, and the derived value stands";

    /// <summary>
    /// The samples a measure needs: the count at which the standard error of its mean is under the rating's own L1 error for that input, and never fewer than <see cref="MinSamples"/>. The error of a mean falls with the
    /// square root of the count, so from <paramref name="samples"/> with a relative error of <paramref name="relativeError"/> that count is <c>samples x (relativeError / ratingError)^2</c>.
    /// </summary>
    public static int Needed(int samples, double relativeError, double ratingError)
    {
        if (samples <= 0 || !double.IsFinite(relativeError) || !(ratingError > 0))
        {
            return int.MaxValue;
        }

        var count = Math.Ceiling(samples * (relativeError / ratingError) * (relativeError / ratingError));
        return count >= int.MaxValue ? int.MaxValue : Math.Max(MinSamples, (int)count);
    }

    /// <summary>
    /// The blend of <paramref name="derived"/> and <paramref name="measured"/>. Under the needed samples it is the derived value. From there each is weighted by the inverse of its squared error: the measure's standard
    /// error, and the derived value's <paramref name="ratingError"/> share of the larger of the two.
    /// </summary>
    public static Blend Of(string what, double derived, Measured measured, double ratingError)
    {
        var relative = measured.StandardError == 0 ? 0 : measured.Mean > 0 ? measured.StandardError / measured.Mean : double.PositiveInfinity;
        var needed = Needed(measured.Samples, relative, ratingError);
        if (measured.Samples < needed)
        {
            return new Blend(what, derived, measured, needed, derived);
        }

        var ours = ratingError * Math.Max(Math.Abs(derived), Math.Abs(measured.Mean));
        var (a, b) = (ours * ours, measured.StandardError * measured.StandardError);
        return new Blend(what, derived, measured, needed, a + b > 0 ? ((derived * b) + (measured.Mean * a)) / (a + b) : derived);
    }

    /// <summary>Her land share on a kind: the derived chance (<see cref="BoltRating.LandChance"/>) beside her landings and resists on it (<see cref="Vitals.KillRate.Of"/>).</summary>
    public static Blend Land(string kind, double derived, int landed, int resisted) =>
        Of("her land share on " + kind, derived, Measured.Share(landed, resisted, derived), LandError);

    /// <summary>A spell's cast cycle: the derived seconds (the server's cast seconds and her loop's) beside the fight's own measure (<see cref="Casting.CastCycleMeter.TryMoments"/>).</summary>
    public static Blend Cycle(string spell, double derived, int count, double sum, double sumOfSquares) =>
        Of("her cast cycle of " + spell, derived, Measured.OfSamples(count, sum, sumOfSquares), CycleError);

    /// <summary>A kind's damage a second on her: the derived rate (<see cref="Incoming.PerSecond"/>) beside what the threat board heard of it.</summary>
    public static Blend Damage(string kind, double derived, int hits, double damage, double biggestHit, double seconds) =>
        Of("the damage a second of " + kind, derived, Measured.Rate(hits, damage, biggestHit, seconds), DamageError);

    /// <summary>Her sheet with her loop's seconds read from <paramref name="cycle"/>: what the cycle holds over the server's <paramref name="castSeconds"/> of the spell measured.</summary>
    public static HerSheet Her(HerSheet her, in Blend cycle, double castSeconds, CalibrationMode mode, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(her);
        var value = cycle.Use(mode, log);
        return mode == CalibrationMode.Apply && cycle.Enough ? her with { LoopSeconds = Math.Max(0, value - castSeconds) } : her;
    }

    /// <summary>
    /// A kind's rating with her land share read from <paramref name="land"/>: the bolts of a kill go as the derived chance over the blended one, and the seconds and the mana with them; the opener's stay. The kind's own
    /// regeneration over the added casts is not rated again.
    /// </summary>
    public static KindRating Kind(HerSheet her, in KindRating rating, in Blend land, CalibrationMode mode, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(her);
        var value = land.Use(mode, log);
        if (mode != CalibrationMode.Apply || !land.Enough || !rating.Rated || value == land.Derived)
        {
            return rating;
        }

        var best = rating.Best;
        var cycle = best.Bolt.CastSeconds + her.LoopSeconds;
        var casts = value > 0 ? best.CastsToKill * land.Derived / value : double.PositiveInfinity;
        return rating with
        {
            Best = best with
            {
                LandChance = value,
                CastsToKill = casts,
                SecondsPerKill = best.SecondsPerKill + ((casts - best.CastsToKill) * cycle),
                ManaPerKill = best.ManaPerKill + ((casts - best.CastsToKill) * best.Bolt.Mana),
            },
        };
    }

    /// <summary>A kind's damage on her with its rate read from <paramref name="damage"/>: more or fewer of the same hits land, so the sizes of the hits and the p95 hit stay.</summary>
    public static Incoming On(in Incoming incoming, in Blend damage, CalibrationMode mode, Action<string>? log = null)
    {
        var value = damage.Use(mode, log);
        if (mode != CalibrationMode.Apply || !damage.Enough || value == damage.Derived)
        {
            return incoming;
        }

        if (!(incoming.PerSecond > 0))
        {
            log?.Invoke(ZeroIncomingTodo + ": " + damage.What);
            return incoming;
        }

        var scale = value / incoming.PerSecond;
        static HitSide Scaled(in HitSide side, double by) => side with { PerSecond = side.PerSecond * by, HitsPerSecond = side.HitsPerSecond * by };
        return incoming with { Melee = Scaled(incoming.Melee, scale), Spells = Scaled(incoming.Spells, scale) };
    }
}
