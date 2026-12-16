using Lifestone.Client.Options;

namespace Lifestone.Client.Session.Rating;

/// <summary>The rating's command-line options (<see cref="OptionCatalog.Rating"/>).</summary>
/// <param name="TrivialShare">The cutoff for <see cref="Trivial"/> as a share of her maximum health.</param>
public sealed record RatingOptions(double TrivialShare)
{
    public const string TrivialShareName = "--rating-trivial-share";

    public const string ErrorPrefix = "bad rating option: ";

    public IReadOnlyList<string> Errors { get; init; } = [];

    public static RatingOptions FromArguments(IEnumerable<CommandLineArgument> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var share = Trivial.DefaultShare;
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
            }
        }

        return new RatingOptions(share) { Errors = errors };
    }
}
