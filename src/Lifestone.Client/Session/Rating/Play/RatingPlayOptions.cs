using Lifestone.Client.Options;

namespace Lifestone.Client.Session.Rating;

/// <summary>What the rating does in play (<c>--rating-in-play</c>, docs/rating.md, "In play").</summary>
public enum RatingPlayMode
{
    /// <summary>The play before it: no map is built and nothing is rated.</summary>
    Off,

    /// <summary>The rating's pick is logged beside today's ground at each buff cycle, and nothing changes.</summary>
    Report,

    /// <summary>As <see cref="Report"/>, and the pick is the one the game stands on: see docs/rating.md, "In play".</summary>
    On,
}

/// <summary>The option <c>--rating-in-play</c> (<see cref="OptionCatalog.Rating"/>).</summary>
/// <param name="Mode">The mode; <see cref="RatingPlayMode.Off"/> without the option.</param>
public sealed record RatingPlayOptions(RatingPlayMode Mode)
{
    public const string Name = "--rating-in-play";

    public const string ErrorPrefix = "bad rating option: ";

    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Legacy mode values remain readable for diagnostics. The live level-up job always makes the pick.</summary>
    public static RatingPlayOptions FromArguments(IEnumerable<CommandLineArgument> args, bool automaticHunt = false)
    {
        ArgumentNullException.ThrowIfNull(args);
        var mode = RatingPlayMode.Off;
        var errors = new List<string>();
        foreach (var argument in args)
        {
            if (argument.Name != Name)
            {
                continue;
            }

            switch (argument.Value)
            {
                case "off":
                    mode = RatingPlayMode.Off;
                    break;
                case "report":
                    mode = RatingPlayMode.Report;
                    break;
                case "on":
                    mode = RatingPlayMode.On;
                    break;
                default:
                    errors.Add($"{ErrorPrefix}{Name}: '{argument.Value}' is not off, report or on");
                    break;
            }
        }

        return new RatingPlayOptions(automaticHunt ? RatingPlayMode.On : mode) { Errors = errors };
    }
}
