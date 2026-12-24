namespace Lifestone.Client.Session.Rating;

/// <summary>
/// The upper tail of a sum of hits from its first three cumulants (a creature's are those of its cadence, <see cref="Incoming.Cadence"/>): the translated gamma approximation (docs/rating.md, "A group"). A normal tail leaves the skew of a few
/// large hits out and reads a burst as rarer than it is. No game rule and no game number. Allocates nothing.
/// </summary>
public static class TailMath
{
    /// <summary>
    /// The chance the sum reaches <paramref name="level"/>. The sum has the mean, the variance and the third cumulant given: for hits of rate r a second over t seconds these are r t E[X], r t E[X^2] and r t E[X^3]. A gamma
    /// distribution moved along the axis is fitted to the three (Bowers et al., Actuarial Mathematics, 1997, section 12.5) and its tail read. A level at or under the mean is taken as reached.
    /// </summary>
    public static double SkewedTail(double mean, double variance, double thirdCumulant, double level) => level <= mean ? 1.0 : SkewedUpper(mean, variance, thirdCumulant, level);

    /// <summary>
    /// The chance that a loss ever reaches <paramref name="level"/>, however long it goes on, against a steady <paramref name="gain"/>, all of them a second: Lundberg's bound e^(-r level), where r is the positive root of
    /// mean + r variance / 2 + r^2 third / 6 = gain, the loss's cumulants. 1 where it takes as much as the gain.
    /// </summary>
    public static double EverReached(double mean, double variance, double thirdCumulant, double gain, double level)
    {
        var over = gain - mean;
        if (!(over > 0) || !(level > 0))
        {
            return 1;
        }

        var root = thirdCumulant > 0 ? (Math.Sqrt((variance * variance / 4) + (2 * thirdCumulant * over / 3)) - (variance / 2)) / (thirdCumulant / 3) : 2 * over / variance;
        return Math.Exp(-root * level);
    }

    /// <summary>The fitted distribution's own chance of a sum over <paramref name="level"/>, at any level: <see cref="SkewedTail"/> without its reading of a level at or under the mean as reached.</summary>
    public static double SkewedUpper(double mean, double variance, double thirdCumulant, double level)
    {
        if (!(variance > 0))
        {
            return level < mean ? 1.0 : 0.0;
        }

        var sigma = Math.Sqrt(variance);
        var skew = thirdCumulant / (variance * sigma);
        if (!(skew > MinSkew))
        {
            return RatingMath.UpperTail((level - mean) / sigma);
        }

        var shape = 4.0 / (skew * skew);
        var rate = 2.0 / (skew * sigma);
        return UpperGamma(shape, rate * (level - mean + (2.0 * sigma / skew)));
    }

    /// <summary>Under this skew the fitted gamma is a normal to the 7 digits <see cref="RatingMath.UpperTail"/> holds.</summary>
    private const double MinSkew = 1e-4;

    /// <summary>
    /// What a normal sum lies over a level, 0 where it does not reach it: the chance that it does, and the mean, the variance and the third central moment of the part over it.
    /// </summary>
    /// <param name="over">The sum's mean less the level.</param>
    /// <param name="variance">The sum's variance.</param>
    public static (double Chance, double Mean, double Variance, double Third) Excess(double over, double variance)
    {
        if (!(variance > 0))
        {
            return (over > 0 ? 1.0 : 0.0, Math.Max(0, over), 0, 0);
        }

        var sigma = Math.Sqrt(variance);
        var chance = RatingMath.UpperTail(-over / sigma);
        var density = sigma * Math.Exp(-(over * over) / (2 * variance)) / Math.Sqrt(2 * Math.PI);
        var mean = Math.Max(0, (over * chance) + density);
        var square = ((over * over) + variance) * chance + (over * density);
        var cube = ((over * over * over) + (3 * over * variance)) * chance + (((over * over) + (2 * variance)) * density);
        return (chance, mean, Math.Max(0, square - (mean * mean)), cube - (3 * mean * square) + (2 * mean * mean * mean));
    }

    /// <summary>
    /// The regularized upper incomplete gamma function Q(a, x): its series under x &lt; a + 1 and its continued fraction over (Press et al., Numerical Recipes, 3rd ed., section 6.2). A shape over
    /// <see cref="WilsonHilfertyShape"/> is read by the Wilson-Hilferty cube root (1931).
    /// </summary>
    public static double UpperGamma(double a, double x)
    {
        if (!(x > 0))
        {
            return 1.0;
        }

        if (a > WilsonHilfertyShape)
        {
            var ninth = 1.0 / (9.0 * a);
            return RatingMath.UpperTail((Math.Cbrt(x / a) - (1.0 - ninth)) / Math.Sqrt(ninth));
        }

        var front = Math.Exp((a * Math.Log(x)) - x - LogGamma(a));
        if (x < a + 1.0)
        {
            var (term, sum, n) = (1.0 / a, 1.0 / a, a);
            for (var i = 0; i < Steps && Math.Abs(term) > Math.Abs(sum) * Epsilon; i++)
            {
                n += 1.0;
                term *= x / n;
                sum += term;
            }

            return Math.Clamp(1.0 - (sum * front), 0.0, 1.0);
        }

        // the modified Lentz evaluation of the continued fraction
        var b = x + 1.0 - a;
        var c = 1.0 / Tiny;
        var d = 1.0 / b;
        var h = d;
        for (var i = 1; i <= Steps; i++)
        {
            var an = -i * (i - a);
            b += 2.0;
            d = (an * d) + b;
            d = Math.Abs(d) < Tiny ? Tiny : d;
            c = b + (an / c);
            c = Math.Abs(c) < Tiny ? Tiny : c;
            d = 1.0 / d;
            var delta = d * c;
            h *= delta;
            if (Math.Abs(delta - 1.0) < Epsilon)
            {
                break;
            }
        }

        return Math.Clamp(front * h, 0.0, 1.0);
    }

    /// <summary>The shape past which the cube root stands in, and the stops of the series and the fraction. Not game numbers.</summary>
    private const double WilsonHilfertyShape = 2000.0, Epsilon = 1e-12, Tiny = 1e-300;

    private const int Steps = 2000;

    private static readonly double[] Lanczos =
    [
        0.99999999999980993, 676.5203681218851, -1259.1392167224028, 771.32342877765313, -176.61502916214059, 12.507343278686905, -0.13857109526572012, 9.9843695780195716e-6, 1.5056327351493116e-7,
    ];

    /// <summary>ln Gamma(x) for x &gt; 0, by Lanczos' approximation (g = 7, nine terms; Numerical Recipes section 6.1).</summary>
    public static double LogGamma(double x)
    {
        if (x < 0.5)
        {
            return Math.Log(Math.PI / Math.Abs(Math.Sin(Math.PI * x))) - LogGamma(1.0 - x);
        }

        x -= 1.0;
        var sum = Lanczos[0];
        for (var i = 1; i < Lanczos.Length; i++)
        {
            sum += Lanczos[i] / (x + i);
        }

        var t = x + 7.5;
        return (0.5 * Math.Log(2.0 * Math.PI)) + ((x + 0.5) * Math.Log(t)) - t + Math.Log(sum);
    }
}
