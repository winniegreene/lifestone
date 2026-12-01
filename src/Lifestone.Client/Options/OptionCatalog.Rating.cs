namespace Lifestone.Client.Options;

public static partial class OptionCatalog
{
    /// <summary>The rating (docs/rating.md); parsed by src/Lifestone.Client/Session/Rating/RatingOptions.cs (<c>RatingOptions.FromArguments</c>).</summary>
    public static OptionGroup Rating() => new("Rating", "main scene and headless host",
    [
        new("--rating-trivial-share", "F", "The share of her maximum health, above 0 and under 1, a creature's or a group's damage on her must stay under to be trivial, every hit that lands taken at its p95 size; on a walk that is the damage until she has outrun it, and for one still on her at the walk's goal the fight she has there. Default 0.05 (the owner, 2026-11-30, from the history table of cache/rating/trivial-history-20261130T214444Z.md, docs/rating.md section 9: 158 of 487 walk fights run past, 1,708 s saved, 6 exceptions, 0 retreats)."),
        new("--rating-calibrate", "report|apply|off", "The rating's calibration in play (docs/rating.md section 10): her measured land share, cast cycle and each kind's measured damage on her, blended into the derived inputs once each has the samples it needs. Default off. With no value, or report, every blend is logged with its sample count and both values and nothing changes; apply uses the blends."),
    ], OptionScenes.Main | OptionScenes.Headless);
}
