using System.Globalization;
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

/// <summary>Which Prismatic Taper line stands for the session (<see cref="BuffBotCover.Tapers"/>).</summary>
public enum TaperRule
{
    /// <summary>The ground's own stock line.</summary>
    Ground,

    /// <summary>The ruling's line while she works with the buff bot.</summary>
    WithBot,

    /// <summary>The ruling's line once she buffs herself.</summary>
    SelfBuffs,
}

/// <summary>
/// The owner's ruling of 2026-11-27 on the Prismatic Taper line (docs/autopilot-rules.md, "The cut-over from the buff bot"): for the climber with all four foci held, keep 750 and go to town under 25 while
/// she works with the buff bot, keep 1,500 and go to town under 25 once she buffs herself, and never go to town for tapers while she holds more than 50. These are policy figures, the owner's, not game facts.
/// </summary>
public static class TaperRuling
{
    /// <summary>The keep while she works with the bot.</summary>
    public const int BotKeep = 750;

    /// <summary>The keep once she buffs herself.</summary>
    public const int SelfKeep = 1500;

    /// <summary>The count under which she goes to town for tapers.</summary>
    public const int TripUnder = 25;

    /// <summary>She never goes to town for tapers while she holds more than this.</summary>
    public const int NeverTripOver = 50;

    /// <summary>The named TODO of the player's own setting of these figures.</summary>
    public const string PlayerSettingTodo = "TODO(m6-taper-player-setting)";

    /// <summary>The keep of <paramref name="rule"/>, or 0 for the ground's.</summary>
    /// <param name="rule">The rule.</param>
    public static int KeepOf(TaperRule rule) => rule switch
    {
        TaperRule.WithBot => BotKeep,
        TaperRule.SelfBuffs => SelfKeep,
        _ => 0,
    };

    /// <summary>
    /// The ruled line over the ground's <paramref name="ground"/>: the rule's keep (never under <paramref name="planned"/> over the trip line, the buff plan's want), the trip line <see cref="TripUnder"/> held at
    /// most <see cref="NeverTripOver"/>, and the ground's stop line never over the trip line. The ground's line for <see cref="TaperRule.Ground"/>.
    /// </summary>
    /// <param name="ground">The ground's stock line.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="planned">The buff plan's keep of tapers before the next trip (<see cref="ComponentNeeds.KeepOf"/>), or 0.</param>
    public static StockLine Line(StockLine ground, TaperRule rule, int planned = 0)
    {
        ArgumentNullException.ThrowIfNull(ground);
        if (rule == TaperRule.Ground)
        {
            return ground;
        }

        var trip = Math.Min(TripUnder, NeverTripOver);
        return ground with { Keep = Math.Max(KeepOf(rule), trip + Math.Max(0, planned)), TripUnder = trip, StopUnder = Math.Min(ground.StopUnder, trip) };
    }

    /// <summary>The rule in words for the log.</summary>
    /// <param name="rule">The rule.</param>
    public static string Words(TaperRule rule) => rule switch
    {
        TaperRule.WithBot => string.Create(CultureInfo.InvariantCulture, $"the ruling's line while she works with the buff bot: keep {BotKeep}, a trip under {TripUnder} (the owner, 2026-11-27; {PlayerSettingTodo})"),
        TaperRule.SelfBuffs => string.Create(CultureInfo.InvariantCulture, $"the ruling's line once she buffs herself: keep {SelfKeep}, a trip under {TripUnder} (the owner, 2026-11-27; {PlayerSettingTodo})"),
        _ => "the ground's own line",
    };
}
