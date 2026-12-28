using System.Globalization;
using System.Text;

namespace Lifestone.Client.Session.Vitals;

/// <summary>One creature that will catch her anyway on a travel leg's walk, as <see cref="AsTheyCome.Decide"/> reads it.</summary>
/// <param name="Guid">Its guid.</param>
/// <param name="Name">Its name.</param>
/// <param name="Metres">Its distance now where the client draws it.</param>
/// <param name="Heard">True when its name is heard attacking her: the live race already prices it (its kind's incoming and its health on the kill side, by name); false: it is not yet on the race, and is added to it here.</param>
/// <param name="IncomingPerSecond">The damage a second it deals her once on her, derived on her live defences (the vitals guard's own read), or null when not read.</param>
/// <param name="LargestHit">Its largest hit on her (a critical, on her armour and live resistance), 0 when not read.</param>
/// <param name="Health">Its known remaining health, or null when not known.</param>
/// <param name="KillSeconds">Her seconds to kill it (her measured, else derived, damage a second on its kind; infinity when her bolts land on none), or null when not read.</param>
/// <param name="Why">Its read in words (its pace against hers, its chase, the numbers and their sources).</param>
public readonly record struct ComingCreature(uint Guid, string Name, double Metres, bool Heard, double? IncomingPerSecond, double LargestHit, double? Health, double? KillSeconds, string Why)
{
    /// <summary>What it costs his stamina, for a role that swings.</summary>
    public StaminaCost Stamina { get; init; }
}

/// <summary>What <see cref="AsTheyCome.Decide"/> answers.</summary>
/// <param name="Stand">The guids she stands and fights as they come, nearest first: every heard one and the first <see cref="Added"/> not heard; empty: she runs on, as before.</param>
/// <param name="Added">How many of the creatures not yet on the race the race with them still reads won.</param>
/// <param name="Left">The ones left to the run (the race with one more reads lost, or its numbers are not read), nearest first.</param>
/// <param name="Why">The decision in words with the race's numbers.</param>
/// <param name="Race">The race she stands on (with the ones she stands for), or null when she runs on.</param>
public sealed record AsTheyComeAnswer(IReadOnlyList<uint> Stand, int Added, IReadOnlyList<uint> Left, string Why, LosingRaceInput? Race)
{
    /// <summary>True when she stands and fights.</summary>
    public bool Stops => Stand.Count > 0;
}

/// <summary>
/// M6 fight as they come (the owner's ruling of 2026-11-22; sprint run 10, <c>cache/m6/sprint/run10/step3-levelup.log</c>: on the Tusker Holding's approach she ran past creatures by the run-past rule, the Reapers, level 115 and
/// 14.1 m/s against her 7.7, came to her together and the races were lost at 09:02:21.547, 09:14:23.887 and 09:24:50.034 UTC, the first with 11 attackers and 5,348 health left at her 22.9 damage a second; docs/session.md section 196):
/// on a travel leg a creature that will catch her anyway (it is chasing her and keeps pace with her run, <see cref="RunPast.KeepsPace"/>) is fought as it comes while the live race with it reads won, so no train forms. Pure, from the
/// survival layer's own race (<see cref="LosingRace"/>: the heal she can sustain against the incoming, the kill seconds against the attackers' health); the travel leg reads it each frame of a walk (<c>TravelLegRunPast.cs</c>).
/// <list type="bullet">
/// <item><b>The live race first</b>: as the vitals guard reads it now, every attacker heard on her in it. Lost: she stands for none here; she runs on as before, and the survival layer's leave answers the lost race (unchanged).</item>
/// <item><b>The ones heard</b> (their kind is on the race by name) are stood for with the live race.</item>
/// <item><b>The ones not yet on the race</b>, nearest first: each is added to the race (its derived incoming, its largest hit, its health and her seconds to kill it) while the race with it still reads not lost. The first whose race reads lost,
/// or whose numbers are not read (no kill or incoming she can count on), ends the count: it and the farther ones are left to the run, as before. So the count she fights follows the live numbers, never a hand-typed pack size.</item>
/// <item>A race with creatures added has no measured trend for them: the two rates decide (<see cref="LosingRaceInput.TrendPerSecond"/> null), and the race is read again at each frame with what is then on her.</item>
/// </list>
/// Not retail: Lifestone's own rule over the losing race. The race's model is the one the survival layer leaves by: it prices every attacker at once over the whole kill time (<see cref="LosingRace"/>), not one after another.
/// </summary>
public static class AsTheyCome
{
    /// <summary>The decision for <paramref name="coming"/> against the live race <paramref name="live"/> (see the class).</summary>
    /// <param name="live">The vitals guard's race now (its input).</param>
    /// <param name="coming">The creatures that will catch her anyway, any order.</param>
    public static AsTheyComeAnswer Decide(in LosingRaceInput live, IReadOnlyList<ComingCreature> coming)
    {
        ArgumentNullException.ThrowIfNull(coming);
        var c = CultureInfo.InvariantCulture;
        var ordered = coming.OrderBy(x => x.Metres).ToList();
        if (ordered.Count == 0)
        {
            return new AsTheyComeAnswer([], 0, [], "no creature is coming that will catch her", null);
        }

        var a0 = LosingRace.Decide(in live);
        if (a0.Lost)
        {
            return new AsTheyComeAnswer([], 0, [.. ordered.Select(x => x.Guid)], $"the live race reads lost ({LosingRace.Words(in live, in a0)}): she stands for none of them, she runs on as before and the survival layer's leave answers the race", null);
        }

        var stand = ordered.Where(x => x.Heard).Select(x => x.Guid).ToList();
        var unheard = ordered.Where(x => !x.Heard).ToList();
        var race = live;
        var raceWords = LosingRace.Words(in live, in a0);
        var added = 0;
        string? stopped = null;
        foreach (var x in unheard)
        {
            if (x.IncomingPerSecond is not { } incoming || x.Health is not { } health || x.KillSeconds is not { } kill)
            {
                stopped = string.Create(c, $"'{x.Name}' 0x{x.Guid:X8} at {x.Metres:0.0} m: its race is not read ({x.Why}): no kill or incoming she can count on, so it and the farther ones are left to the run");
                break;
            }

            var next = With(in race, string.Create(c, $"'{x.Name}' 0x{x.Guid:X8} {incoming:0.#}/s derived, not yet on her"), incoming, x.LargestHit, health, kill, x.Stamina);
            var answer = LosingRace.Forecast(in next); // one more on her: can she win that? (the leave itself is the live race's)
            if (answer.Lost)
            {
                stopped = string.Create(c, $"with '{x.Name}' 0x{x.Guid:X8} at {x.Metres:0.0} m too the race reads {LosingRace.Words(in next, in answer)}: it and the farther ones are left to the run");
                break;
            }

            (race, raceWords) = (next, LosingRace.Words(in next, in answer));
            stand.Add(x.Guid);
            added++;
        }

        var left = ordered.Where(x => !stand.Contains(x.Guid)).Select(x => x.Guid).ToList();
        var words = new StringBuilder();
        words.Append(c, $"{stand.Count} of the {ordered.Count} that will catch her are fought as they come ({stand.Count - added} heard on her, {added} added to the race); the race with them: {raceWords}");
        if (stopped is not null)
        {
            words.Append("; ").Append(stopped);
        }

        return new AsTheyComeAnswer(stand, added, left, words.ToString(), stand.Count > 0 ? race : null);
    }

    /// <summary>
    /// The race <paramref name="race"/> with one more creature on her: its <paramref name="incoming"/> added, its <paramref name="largest"/> hit the largest when larger, its <paramref name="health"/> on the kill side with her
    /// <paramref name="kill"/> seconds for it (her damage a second over all of them: their health over their kill seconds), and no measured trend (the rates decide).
    /// </summary>
    /// <param name="race">The race so far.</param>
    /// <param name="who">It in the incoming's words.</param>
    /// <param name="incoming">Its damage a second on her.</param>
    /// <param name="largest">Its largest hit on her.</param>
    /// <param name="health">Its health.</param>
    /// <param name="kill">Her seconds to kill it.</param>
    /// <param name="stamina">What it costs his stamina; added only to a race that counts it (<see cref="LosingRaceInput.Stamina"/>).</param>
    public static LosingRaceInput With(in LosingRaceInput race, string who, double incoming, double largest, double health, double kill, StaminaCost stamina = default)
    {
        var attackers = Math.Max(0, race.Attackers);
        double? seconds = attackers == 0 ? 0 : race.AttackersHealth is { } h && race.KillPerSecond is { } r and > 0 ? h / r : null; // the kill side so far; null: not read, and no kill can be counted on
        var total = (attackers == 0 ? 0 : race.AttackersHealth ?? 0) + Math.Max(0, health);
        var killSeconds = seconds is { } s ? s + Math.Max(0, kill) : double.PositiveInfinity;
        var readable = seconds is not null && !double.IsPositiveInfinity(killSeconds) && killSeconds > 0;
        return race with
        {
            IncomingPerSecond = Math.Max(0, race.IncomingPerSecond) + Math.Max(0, incoming),
            IncomingAllPerSecond = double.NaN,
            IncomingWhy = race.IncomingWhy is { Length: > 0 } kinds && kinds != "no kind heard" ? kinds + ", " + who : who,
            BiggestHit = Math.Max(race.BiggestHit, largest),
            TrendPerSecond = null,
            Attackers = attackers + 1,
            AttackersHealth = readable ? total : null,
            KillPerSecond = readable ? total / killSeconds : null,
            KillUnknown = readable ? null : race.KillUnknown is { } unknown && attackers > 0 ? unknown : "her bolts land on none of them",
            KillDetail = null,
            Stamina = race.Stamina is { } his ? his with { OnHim = his.OnHim.Plus(in stamina) } : null,
        };
    }
}
