using Lifestone.Client.Options;

namespace Lifestone.Client.Session.Rating;

/// <summary>The rating's command-line options (<see cref="OptionCatalog.Rating"/>).</summary>
/// <param name="TrivialShare">The cutoff for <see cref="Trivial"/> as a share of her maximum health.</param>
/// <param name="Calibrate">What the calibration in play does (<see cref="Calibration"/>).</param>
public sealed record RatingOptions(double TrivialShare, CalibrationMode Calibrate)
{
    public const string TrivialShareName = "--rating-trivial-share";

    public const string CalibrateName = "--rating-calibrate";

    public const string ErrorPrefix = "bad rating option: ";

    public IReadOnlyList<string> Errors { get; init; } = [];

    public static RatingOptions FromArguments(IEnumerable<CommandLineArgument> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var (share, calibrate) = (Trivial.DefaultShare, CalibrationMode.Off);
        var errors = new List<string>();
        foreach (var argument in args)
        {
            var scratch = new List<string>(1);
            switch (argument.Name)
            {
                case TrivialShareName:
                    var value = OptionValues.Double(argument, scratch, double.NaN);
                    if (scratch.Count == 0 && value is > 0 and < 1)
                    {
                        share = value;
                    }
                    else
                    {
                        errors.Add(ErrorPrefix + (scratch.Count > 0 ? scratch[0] : $"{argument.Name}: '{argument.Value}' is not more than 0 and less than 1"));
                    }

                    break;
                case CalibrateName:
                    calibrate = OptionValues.Choice(argument, scratch, calibrate, (string.Empty, CalibrationMode.Report), ("report", CalibrationMode.Report), ("apply", CalibrationMode.Apply), ("off", CalibrationMode.Off));
                    errors.AddRange(scratch.Select(e => ErrorPrefix + e));
                    break;
            }
        }

        return new RatingOptions(share, calibrate) { Errors = errors };
    }
}
