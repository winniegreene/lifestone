namespace Lifestone.Client.Session.Rating;

/// <summary>The rating's mathematics that is no game rule.</summary>
public static class RatingMath
{
    /// <summary>
    /// The standard normal's upper tail, 1 - Phi(z), by Abramowitz and Stegun's formula 26.2.17 (Handbook of Mathematical Functions, 1964; absolute error under 7.5e-8). A mathematical constant set, not a game number.
    /// </summary>
    public static double UpperTail(double z)
    {
        var x = Math.Abs(z);
        var t = 1.0 / (1.0 + (0.2316419 * x));
        var poly = t * (0.319381530 + (t * (-0.356563782 + (t * (1.781477937 + (t * (-1.821255978 + (t * 1.330274429))))))));
        var upper = Math.Exp(-x * x / 2) / Math.Sqrt(2 * Math.PI) * poly;
        return z >= 0 ? upper : 1 - upper;
    }
}
