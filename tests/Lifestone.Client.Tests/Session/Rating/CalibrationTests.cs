using Lifestone.Client.Options;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Rating;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>The rating's calibration in play (docs/rating.md, "Calibration in play"), on synthetic numbers: none of them is a game fact.</summary>
public sealed class CalibrationTests
{
    private static readonly CreatureCapabilities Kind = Bestiary.Find(RatingFixtures.Golem)!;

    /// <summary>The samples a measure needs: where its mean's standard error is under the rating's own error, and never fewer than the bar's 20.</summary>
    [Theory]
    [InlineData(100, 0.02, 0.01, 400)] // twice the error wanted: four times the samples
    [InlineData(100, 0.005, 0.01, 25)]
    [InlineData(10, 0.001, 0.01, Calibration.MinSamples)] // an error already under: the floor stands
    [InlineData(50, 0.0, 0.01, Calibration.MinSamples)]
    [InlineData(0, 0.02, 0.01, int.MaxValue)] // nothing measured
    [InlineData(5, double.PositiveInfinity, 0.01, int.MaxValue)] // no error known
    public void The_samples_needed(int samples, double relativeError, double ratingError, int needed) =>
        Assert.Equal(needed, Calibration.Needed(samples, relativeError, ratingError));

    /// <summary>Each of the three blends keeps the derived value under its samples and moves toward the measure by the two errors once it has them.</summary>
    [Fact]
    public void A_blend_changes_nothing_under_its_samples_and_weighs_by_the_errors_from_there()
    {
        // her land share: 18 of 20 says what the rating says; 7,200 casts at 0.75 are still short of the rating's 0.6 %; 20,000 are not
        var few = Calibration.Land("a kind", 0.9, 18, 2);
        Assert.Equal((false, 0.9, 20), (few.Enough, few.Blended, few.Measure.Samples));
        var short_ = Calibration.Land("a kind", 0.9, 5400, 1800);
        Assert.True(short_.Needed > 7200);
        Assert.Equal((false, 0.9), (short_.Enough, short_.Blended));
        var land = Calibration.Land("a kind", 0.9, 15000, 5000);
        Assert.True(land.Enough);
        Assert.Equal(0.7500, land.Measure.Mean, 4);
        Assert.Equal(0.7865, land.Blended, 4); // the rating's error 0.0054 against the measure's 0.0031: the measure weighs three quarters

        // her cast cycle: 19 cycles are under the floor; 30 that agree to the last digit carry no error of their own and stand
        Assert.Equal((false, 3.0), (Calibration.Cycle("a bolt", 3.0, 19, 19 * 3.4, 19 * 3.4 * 3.4).Enough, Calibration.Cycle("a bolt", 3.0, 19, 19 * 3.4, 19 * 3.4 * 3.4).Blended));
        var cycle = Calibration.Cycle("a bolt", 3.0, 30, 30 * 3.4, 30 * 3.4 * 3.4);
        Assert.True(cycle.Enough);
        Assert.Equal(3.4, cycle.Blended, 6);

        // cycles that spread: 2, 4, 2, 4 ... have a mean of 3 and an error of 1.02 / sqrt(40) = 0.16, 5 % of it, far over the rating's 0.8 %
        var spread = Calibration.Cycle("a bolt", 3.3, 40, 120, 400);
        Assert.Equal(3.0, spread.Measure.Mean, 9);
        Assert.Equal(Math.Sqrt(40.0 / 39 / 40), spread.Measure.StandardError, 9);
        Assert.Equal((false, 3.3), (spread.Enough, spread.Blended));

        // a kind's damage a second: 400 hits of a mean 10 and a biggest 20 in 2,000 s are 2 a second, sure to sqrt(400 x 10 x 20) / 2,000 = 0.141; 100 hits at the same rate are not enough
        var damage = Calibration.Damage("a kind", 1.0, 400, 4000, 20, 2000);
        Assert.Equal((2.0, 185, true), (damage.Measure.Mean, damage.Needed, damage.Enough));
        Assert.Equal(Math.Sqrt(400 * 10 * 20) / 2000, damage.Measure.StandardError, 12);
        Assert.Equal(1.6839, damage.Blended, 4);
        var early = Calibration.Damage("a kind", 1.0, 100, 1000, 20, 500);
        Assert.Equal((185, false, 1.0), (early.Needed, early.Enough, early.Blended));

        // a kind that never hit her has no rate to blend
        Assert.Equal((false, 1.0), (Calibration.Damage("a kind", 1.0, 0, 0, 0, 600).Enough, Calibration.Damage("a kind", 1.0, 0, 0, 0, 600).Blended));
    }

    /// <summary>Off says and changes nothing; report logs every blend with its count and both values and changes nothing; apply uses a blend that has its samples.</summary>
    [Fact]
    public void The_modes()
    {
        var blend = Calibration.Damage("a kind", 1.0, 400, 4000, 20, 2000);
        var lines = new List<string>();

        Assert.Equal(1.0, blend.Use(CalibrationMode.Off, lines.Add));
        Assert.Empty(lines);

        Assert.Equal(1.0, blend.Use(CalibrationMode.Report, lines.Add));
        Assert.Equal("calibration: the damage a second of a kind: derived 1, measured 2 +/- 0.1414 over 400 samples of 185 needed; would use 1.6839 (report only)", Assert.Single(lines));

        lines.Clear();
        Assert.Equal(blend.Blended, blend.Use(CalibrationMode.Apply, lines.Add));
        Assert.EndsWith("uses 1.6839", Assert.Single(lines), StringComparison.Ordinal);

        lines.Clear();
        var early = Calibration.Damage("a kind", 1.0, 100, 1000, 20, 500);
        Assert.Equal(1.0, early.Use(CalibrationMode.Apply, lines.Add));
        Assert.EndsWith("over 100 samples of 185 needed; keeps the derived value", Assert.Single(lines), StringComparison.Ordinal);
    }

    /// <summary>The blends in the rating's inputs: her loop's seconds from the cycle, a kill's casts from the land share, a kind's hits a second from its damage.</summary>
    [Fact]
    public void The_blends_go_into_the_rating_s_inputs_only_when_applied()
    {
        var her = RatingFixtures.Synthetic();
        var cycle = Calibration.Cycle("a bolt", 3.0, 30, 30 * 3.4, 30 * 3.4 * 3.4);
        Assert.Same(her, Calibration.Her(her, cycle, 3.0, CalibrationMode.Report));
        Assert.Same(her, Calibration.Her(her, Calibration.Cycle("a bolt", 3.0, 19, 19 * 3.4, 19 * 3.4 * 3.4), 3.0, CalibrationMode.Apply));
        Assert.Equal(0.4, Calibration.Her(her, cycle, 3.0, CalibrationMode.Apply).LoopSeconds, 6);

        // four bolts a kill at a land chance of 0.9, 2 s and 10 mana a cast: at 0.7865 they are 4 x 0.9 / 0.7865
        var bolt = new BoltLine(0, 5, 84, "synthetic bolt", 60, 120, 200, 1.0, 10, 2.0);
        var rating = new KindRating(Kind.Wcid, 100, new BoltRating(bolt, false, 1, 0.9, 50, 0, 4, 8, 40, 1000), 1, null);
        var land = Calibration.Land("a kind", 0.9, 15000, 5000);
        Assert.Equal(rating, Calibration.Kind(her, rating, land, CalibrationMode.Report));
        var applied = Calibration.Kind(her, rating, land, CalibrationMode.Apply).Best;
        var casts = 4 * 0.9 / land.Blended;
        Assert.Equal((land.Blended, casts), (applied.LandChance, applied.CastsToKill));
        Assert.Equal(8 + ((casts - 4) * 2.0), applied.SecondsPerKill, 9);
        Assert.Equal(40 + ((casts - 4) * 10), applied.ManaPerKill, 9);

        // 1 a second in hits of 10: at 1.68 a second more of the same hits land
        var incoming = new Incoming(Kind.Wcid, new HitSide(0.8, 0.08, 10, 100, 10), new HitSide(0.2, 0.01, 20, 400, 20), 20, 0x4, 3, 18, true, null);
        var damage = Calibration.Damage("a kind", incoming.PerSecond, 400, 4000, 20, 2000);
        Assert.Equal(incoming, Calibration.On(incoming, damage, CalibrationMode.Report));
        var on = Calibration.On(incoming, damage, CalibrationMode.Apply);
        Assert.Equal(damage.Blended, on.PerSecond, 9);
        Assert.Equal(incoming.HitsPerSecond * damage.Blended, on.HitsPerSecond, 9);
        Assert.Equal((20, 10, 100), (on.P95Hit, on.Melee.MeanHit, on.Melee.SecondMoment));

        // the rating reads nothing from a kind that is measured hitting her: named, and left
        var lines = new List<string>();
        var nothing = incoming with { Melee = default, Spells = default };
        Assert.Equal(nothing, Calibration.On(nothing, Calibration.Damage("a kind", 0, 400, 4000, 20, 2000), CalibrationMode.Apply, lines.Add));
        Assert.Contains(lines, line => line.StartsWith(Calibration.ZeroIncomingTodo, StringComparison.Ordinal));
    }

    /// <summary>The options: the cutoff's default is the owner's 5 %, the calibration is off, and a bare <c>--rating-calibrate</c> reports.</summary>
    [Fact]
    public void The_rating_s_options()
    {
        var options = OptionCatalog.Rating().Options;
        Assert.Equal([RatingOptions.TrivialShareName, RatingOptions.CalibrateName], options.Select(o => o.Name));
        Assert.Contains("Default 0.05 (the owner, 2026-11-30", options[0].Help, StringComparison.Ordinal);

        var none = RatingOptions.FromArguments([]);
        Assert.Equal((0.05, CalibrationMode.Off, 0), (none.TrivialShare, none.Calibrate, none.Errors.Count));
        Assert.Equal(Trivial.DefaultShare, none.TrivialShare);

        static CommandLineArgument Arg(string name, string value) => new(value.Length == 0 ? name : name + "=" + value, name, value, value.Length > 0);
        var given = RatingOptions.FromArguments([Arg(RatingOptions.TrivialShareName, "0.08"), Arg(RatingOptions.CalibrateName, string.Empty)]);
        Assert.Equal((0.08, CalibrationMode.Report, 0), (given.TrivialShare, given.Calibrate, given.Errors.Count));
        Assert.Equal(CalibrationMode.Report, RatingOptions.FromArguments([Arg(RatingOptions.CalibrateName, "report")]).Calibrate);
        Assert.Equal(CalibrationMode.Apply, RatingOptions.FromArguments([Arg(RatingOptions.CalibrateName, "apply")]).Calibrate);
        Assert.Equal(CalibrationMode.Off, RatingOptions.FromArguments([Arg(RatingOptions.CalibrateName, "off")]).Calibrate);

        foreach (var (name, bad) in new[] { (RatingOptions.TrivialShareName, "0"), (RatingOptions.TrivialShareName, "1"), (RatingOptions.TrivialShareName, "-0.1"), (RatingOptions.TrivialShareName, "many"), (RatingOptions.CalibrateName, "always") })
        {
            var refused = RatingOptions.FromArguments([Arg(name, bad)]);
            Assert.Equal((Trivial.DefaultShare, CalibrationMode.Off), (refused.TrivialShare, refused.Calibrate));
            Assert.StartsWith(RatingOptions.ErrorPrefix, Assert.Single(refused.Errors), StringComparison.Ordinal);
        }
    }
}
