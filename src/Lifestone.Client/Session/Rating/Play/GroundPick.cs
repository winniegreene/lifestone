using System.Globalization;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;

namespace Lifestone.Client.Session.Rating;

/// <summary>One ground as the rating rated it for her.</summary>
/// <param name="Key">The ground's key.</param>
/// <param name="Name">Its name.</param>
/// <param name="XpPerHour">The experience an hour the ranking gives her there (the higher of its best spot held and its round walked), or null when it is not rated.</param>
/// <param name="KillsPerHour">The kills an hour of the same figure, 0 when not rated.</param>
/// <param name="Open">False when her level is outside the entry portal's limits.</param>
/// <param name="Generated">True for a ground the solver made, read from the run's grounds folder.</param>
/// <param name="Why">The ranking's reason line, or the named reason it is not rated.</param>
public sealed record RatedGround(string Key, string Name, double? XpPerHour, double KillsPerHour, bool Open, bool Generated, string Why)
{
    /// <summary>True when the ranking scores a spot or a round of it for her: at <see cref="GroundPickRule.DeathBar"/> it scores only those whose packs she survives, judged strict (docs/rating.md section 4).</summary>
    public bool Survives => XpPerHour > 0;
}

/// <summary>The rating's pick beside today's ground (docs/rating.md, "In play").</summary>
/// <param name="Mode">The option's mode.</param>
/// <param name="Today">The ground she would otherwise set off for: her rung's, also while her own switch holds.</param>
/// <param name="TodayRated">Today's ground as rated, or null when it is not among the rated.</param>
/// <param name="Best">The candidate with the most experience an hour, or null when none is rated.</param>
/// <param name="Gain">The best's experience an hour over today's, less one; null when either is unrated.</param>
/// <param name="Leaves">True when the owner's rules let her leave today's ground for <paramref name="Best"/> at the moment the sums were asked.</param>
/// <param name="Why">Which rule gave <paramref name="Leaves"/>.</param>
public sealed record GroundPick(RatingPlayMode Mode, string Today, RatedGround? TodayRated, RatedGround? Best, double? Gain, bool Leaves, string Why)
{
    // Built on the rating thread before publication. Never mutate a plan in an active fight.
    internal IReadOnlyDictionary<string, IReadOnlySet<uint>>? HuntKinds { get; init; }

    /// <summary>True when <see cref="Best"/> is a ground she survives that pays <see cref="GroundPickRule.LeaveGain"/> more than today's, wherever she stood when the sums were asked: <see cref="RatedSwitch"/> takes it at her next departure from town.</summary>
    public bool Wants { get; init; }

    /// <summary>The buff cycle whose sums these are; 0 before <see cref="RatingPlay"/> sets it.</summary>
    public int Cycle { get; init; }

    /// <summary>Which of the run's passes made it, counted from 1: a pass asked again inside a buff cycle has the same <see cref="Cycle"/> and a higher number.</summary>
    public int Pass { get; init; }

    /// <summary>Her level on the sheet the sums were made on.</summary>
    public int Level { get; init; }

    /// <summary>The rated grounds that were no candidate, each with the reason: held, named never to be picked, or generated with no grounds folder given.</summary>
    public IReadOnlyList<string> PassedOver { get; init; } = [];

    /// <summary>What the game does with the pick: <c>no</c>; with the option on, <c>switch</c> when she is setting off from town, or <c>switch-at-town</c> when she is not there yet.</summary>
    public string Acts { get; init; } = "no";

    /// <summary>The one log line of a pick.</summary>
    public string Line(int buffCycle) => string.Create(CultureInfo.InvariantCulture,
        $"rating-pick: mode={Mode.ToString().ToLowerInvariant()} buff_cycle={buffCycle} today={Today} today_xp_h={Xp(TodayRated?.XpPerHour)} rated={Best?.Key ?? "none"} rated_xp_h={Xp(Best?.XpPerHour)} gain={(Gain is { } g ? (g * 100).ToString("+0;-0", CultureInfo.InvariantCulture) + "%" : "unknown")} bar=+{GroundPickRule.LeaveGain * 100:0}% survives={(Best is null ? "unknown" : Best.Survives ? "yes" : "no")} would={(Leaves ? "leave" : "stay")} acts={Acts} why={Why}");

    private static string Xp(double? value) => value is { } v ? v.ToString("0", CultureInfo.InvariantCulture) : "unrated";
}

/// <summary>The owner's rules for picking a dungeon (docs/autopilot-rules.md, "Picking a dungeon"), over the grounds as the rating rated them.</summary>
public static class GroundPickRule
{
    /// <summary>She leaves the known path only for this much more experience an hour (the owner, 2026-11-27).</summary>
    public const double LeaveGain = 0.20;

    /// <summary>The death chance at or under which a pack is one she survives: the spot ranking's own setting (the spots verb's <c>--death-bar</c> default, which dungeon-fit ranks at). Not a game fact.</summary>
    public const double DeathBar = 0.01;

    /// <summary>The death bar under <c>gates = ignore</c>: every pack is scored, whatever the chance it kills her, so the ranking makes no survive verdict. The fights' own retreats are untouched.</summary>
    public const double IgnoredDeathBar = 1.0;

    /// <summary>Her portal quests are not read from the live state, so a way in held by a quest counts as closed.</summary>
    public const string QuestsTodo = "TODO(rating-live-quests): her portal quests are not read from the live state; a quest-held way in counts as closed";

    /// <summary>Her Jump is not read from the live state, so a way that needs a jump's flight counts as one she cannot take.</summary>
    public const string JumpTodo = "TODO(rating-live-jump): her Jump is not read from the live state; a way that needs a flight counts as closed to her";

    /// <summary>One ground rated on its map with her numbers, as the spots verb ranks (<see cref="SpotRanking"/>, at <see cref="SpotPace.MeasuredLive"/>).</summary>
    public static RatedGround Rate(HuntingGround ground, GroundMapRead map, SpotHer her, bool generated)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(her);
        var open = ground.Entry?.Admits(her.Level) ?? true;
        if (map.Map is null)
        {
            return new RatedGround(ground.Key, ground.Name, null, 0, open, generated, map.Line);
        }

        var ranked = SpotRanking.Rank(map.Map, her, 1, null, out var tour);
        var spot = ranked.BestSpots.FirstOrDefault();
        if (spot is null && tour is null)
        {
            return new RatedGround(ground.Key, ground.Name, 0, 0, open, generated, "the ranking scores no spot and no round of it for her");
        }

        return tour is not null && tour.XpPerHour >= (spot?.XpPerHour ?? 0)
            ? new RatedGround(ground.Key, ground.Name, tour.XpPerHour, tour.KillsPerHour, open, generated, "its round: " + tour.Reason)
            : new RatedGround(ground.Key, ground.Name, spot!.XpPerHour, 0, open, generated, "its best spot: " + spot.Reason);
    }

    /// <summary>The pick.</summary>
    /// <param name="mode">The option's mode.</param>
    /// <param name="today">The ground she would otherwise set off for.</param>
    /// <param name="rated">Every ground rated.</param>
    /// <param name="settingOff">True when she is setting off from town.</param>
    /// <param name="toldToSwitch">True when an order steers her ground.</param>
    /// <param name="generatedGiven">True when the run was given a grounds folder: without one a generated ground is no candidate.</param>
    /// <param name="held">Why a ground may not be picked now, by its key (set aside for a buff cycle, held at launch, the vitae hold, not auto in her settings file); null: none is held.</param>
    /// <param name="gatesIgnored">Her settings file's <c>gates = ignore</c>: a rated ground is a candidate whether or not its portal admits her; the sums are made at <see cref="IgnoredDeathBar"/>, so no survive verdict passes a ground over.</param>
    public static GroundPick Decide(RatingPlayMode mode, string today, IReadOnlyList<RatedGround> rated, bool settingOff, bool toldToSwitch, bool generatedGiven = true, Func<string, string?>? held = null, bool gatesIgnored = false)
    {
        ArgumentNullException.ThrowIfNull(today);
        ArgumentNullException.ThrowIfNull(rated);
        var mine = rated.FirstOrDefault(r => r.Key == today);
        var passed = new List<string>();
        var candidates = new List<RatedGround>();
        foreach (var r in rated.Where(r => (r.Open || gatesIgnored) && r.Survives))
        {
            if (r.Key != today && r.Generated && !generatedGiven)
            {
                passed.Add($"{r.Key}: generated, and the run was given no grounds folder");
            }
            else if (r.Key != today && held?.Invoke(r.Key) is { } why)
            {
                passed.Add($"{r.Key}: held: {why}");
            }
            else
            {
                candidates.Add(r);
            }
        }

        var best = candidates.OrderByDescending(r => r.XpPerHour).ThenBy(r => r.Key, StringComparer.Ordinal).FirstOrDefault();
        GroundPick Pick(double? gain, bool wants, string why)
        {
            var acts = mode == RatingPlayMode.On && wants && !toldToSwitch ? (settingOff ? "switch" : "switch-at-town") : "no";
            return new(mode, today, mine, best, gain, wants && (settingOff || toldToSwitch), why) { Wants = wants, PassedOver = passed, Acts = acts };
        }

        if (best is null)
        {
            return Pick(null, false, "no-ground-rated");
        }

        if (best.Key == today)
        {
            return Pick(0, false, "today-is-the-best-rated");
        }

        if (mine?.XpPerHour is not > 0)
        {
            return Pick(null, false, "today-is-unrated:the-known-path-stays");
        }

        var gain = (best.XpPerHour!.Value / mine.XpPerHour.Value) - 1;
        if (gain < LeaveGain - 1e-9) // a fifth more to the rounding of the division
        {
            return Pick(gain, false, "under-the-bar:the-known-path-stays");
        }

        return Pick(gain, true, settingOff || toldToSwitch ? "over-the-bar" : "not-setting-off-from-town-and-not-told-to-switch");
    }
}
