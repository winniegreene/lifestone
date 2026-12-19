namespace Lifestone.Client.Options;

public static partial class OptionCatalog
{
    /// <summary>The rating in play (docs/rating.md, "In play"); parsed by <c>RatingPlayOptions.FromArguments</c> (src/Lifestone.Client/Session/Rating/Play).</summary>
    public static OptionGroup RatingPlay() => new("Rating in play", "main scene",
    [
        new("--rating-in-play", "off|report|on", "Legacy diagnostic mode for other jobs. Automatic level-up hunts always rate allowed areas on a separate background thread and choose their targets from spawns."),
    ], OptionScenes.Main);
}
