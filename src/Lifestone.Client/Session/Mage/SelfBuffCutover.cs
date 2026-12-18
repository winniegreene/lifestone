using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Session.Mage;

/// <summary>The cut-over option (<c>--autopilot-self-buff-cutover</c>; docs/session.md section 201, "The cut-over").</summary>
public enum SelfBuffCutover
{
    /// <summary>Today's play exactly: the bot's buffs call her home until she casts every one of its lines herself.</summary>
    Off,

    /// <summary>As <see cref="Off"/>, with the cut-over judge logged at each buff cycle.</summary>
    Report,

    /// <summary>The cut-over judge acts, and the Prismatic Taper line is the ruling's (<see cref="TaperRuling"/>).</summary>
    On,
}

/// <summary>Which Prismatic Taper buy count stands for the session (<see cref="BuffBotCover.Tapers"/>).</summary>
public enum TaperRule
{
    /// <summary>The ground's own buy count.</summary>
    Ground,

    /// <summary>Her settings file's count while she works with the buff bot.</summary>
    WithBot,

    /// <summary>Her settings file's count once she buffs herself.</summary>
    SelfBuffs,
}

/// <summary>
/// The one Prismatic Taper line (docs/autopilot-rules.md, "Tapers"). Her settings file's <c>taper_trip_under</c> says when she goes home, on every ground and at every level. The rule only says how many she buys: the
/// ground's count, or for the climber with all four foci held her file's count with the bot or self-buffed. The figures (<see cref="TaperFigures"/>) are policy the owner sets, not game facts.
/// </summary>
public static class TaperRuling
{
    /// <summary>The keep of <paramref name="rule"/>, or 0 for the ground's.</summary>
    /// <param name="rule">The rule.</param>
    /// <param name="figures">Her settings file's taper figures.</param>
    public static int KeepOf(TaperRule rule, TaperFigures figures) => rule switch
    {
        TaperRule.WithBot => figures.KeepWithBot,
        TaperRule.SelfBuffs => figures.KeepSelfBuffed,
        _ => 0,
    };

    /// <summary>
    /// The taper line's counts over a line that keeps <paramref name="groundKeep"/>: the rule's keep, never under <paramref name="planned"/> over the trip line. The trip line and the stop line are both
    /// <see cref="TaperFigures.TripUnder"/>: under it she is out of tapers, and nothing holds the trip (<see cref="LogisticsVerdict.IsUnderStop"/>). Allocation-free: the counters read it at every check.
    /// </summary>
    /// <param name="groundKeep">The ground's keep, or what stands of it.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="figures">Her settings file's taper figures.</param>
    /// <param name="planned">The buff plan's keep of tapers before the next trip (<see cref="ComponentNeeds.KeepOf"/>), or 0.</param>
    public static (int Keep, int TripUnder) Counts(int groundKeep, TaperRule rule, TaperFigures figures, int planned = 0)
    {
        var keep = rule == TaperRule.Ground ? groundKeep : KeepOf(rule, figures);
        return (Math.Max(keep, figures.TripUnder + Math.Max(0, planned)), figures.TripUnder);
    }

    /// <summary>The taper line over <paramref name="ground"/> with <see cref="Counts"/>'s figures.</summary>
    /// <param name="ground">The ground's stock line.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="figures">Her settings file's taper figures.</param>
    /// <param name="planned">The buff plan's keep of tapers before the next trip (<see cref="ComponentNeeds.KeepOf"/>), or 0.</param>
    public static StockLine Line(StockLine ground, TaperRule rule, TaperFigures figures, int planned = 0)
    {
        ArgumentNullException.ThrowIfNull(ground);
        var (keep, trip) = Counts(ground.Keep, rule, figures, planned);
        return ground with { Keep = keep, TripUnder = trip, StopUnder = trip };
    }

    /// <summary>The rule in words for the log.</summary>
    /// <param name="rule">The rule.</param>
    /// <param name="figures">Her settings file's taper figures.</param>
    public static string Words(TaperRule rule, TaperFigures figures) => rule switch
    {
        TaperRule.WithBot => string.Create(CultureInfo.InvariantCulture, $"the ruling's line while she works with the buff bot: keep {figures.KeepWithBot}, a trip under {figures.TripUnder} (her settings file's taper_keep_with_bot and taper_trip_under)"),
        TaperRule.SelfBuffs => string.Create(CultureInfo.InvariantCulture, $"the ruling's line once she buffs herself: keep {figures.KeepSelfBuffed}, a trip under {figures.TripUnder} (her settings file's taper_keep_self_buffed and taper_trip_under)"),
        _ => string.Create(CultureInfo.InvariantCulture, $"the ground's buy count, a trip under {figures.TripUnder} (her settings file's taper_trip_under)"),
    };
}
