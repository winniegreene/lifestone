namespace Lifestone.Client.Options;

public static partial class OptionCatalog
{
    /// <summary>The rating in play (docs/rating.md, "In play"); parsed by <c>RatingPlayOptions.FromArguments</c> (src/Lifestone.Client/Session/Rating/Play).</summary>
    public static OptionGroup RatingPlay() => new("Rating in play", "main scene",
    [
        new("--rating-in-play", "off|report|on", "The rating in play (default off; docs/rating.md, \"In play\"). report: at each of her buff cycles the grounds she knows are rated on her live sheet, on a dedicated background thread, with maps built from the dats and kept in the user data, and the rating's pick is logged beside today's ground (rating-pick lines); nothing she does changes. on: the same, and at a departure from town she switches by herself to the rating's pick when it pays 20% or more experience an hour above the ground she would otherwise set off for and the rating says she survives it (rating-switch lines; docs/autopilot-rules.md, \"Picking a dungeon\"); the holds on a ground bind the switch, it takes only a ground that is auto in her settings file (docs/session.md section 220), and an order's hunt takes its place. Kept one release as an override of the settings file's pick (docs/session.md section 220): given, it wins for the run, and the game logs that it overrides the file."),
    ], OptionScenes.Main);
}
