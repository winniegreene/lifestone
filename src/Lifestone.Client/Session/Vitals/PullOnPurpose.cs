using System.Globalization;
using System.Text;

namespace Lifestone.Client.Session.Vitals;

/// <summary>What <see cref="PullOnPurpose.Decide"/> says of one group the route cannot keep out of.</summary>
public enum PullCall
{
    /// <summary>The race with every member on her reads won: she opens the fight on purpose, from her spot.</summary>
    Pull,

    /// <summary>The race reads lost before the last member is on it: the group is more than she can take at once; another route, else the run past as before.</summary>
    TooMany,

    /// <summary>The live race reads lost already: no pull while she is losing; the survival layer's leave answers the race.</summary>
    Losing,

    /// <summary>The race, or a member's numbers, are not read: no judgement, so no pull; the run past as before.</summary>
    Unread,

    /// <summary>
    /// A member she cannot beat: alone on her from a full bar, one of its largest hits puts that bar under the leave line (<see cref="RecallWayOut.LeaveLine"/>: after its largest hit she lasts less than the next heal and the way out need). It is never
    /// pulled: the walk goes round it, else stops before its disc by name.
    /// </summary>
    Deadly,
}

/// <summary>What <see cref="PullOnPurpose.Decide"/> answers.</summary>
/// <param name="Call">The call.</param>
/// <param name="Fits">How many of the group the race with them still reads won (the waker first).</param>
/// <param name="Count">The group's size.</param>
/// <param name="Why">The call in words, with the race's numbers.</param>
/// <param name="Race">The race with every member that fits, or null when none was added.</param>
public sealed record PullAnswer(PullCall Call, int Fits, int Count, string Why, LosingRaceInput? Race)
{
    /// <summary>True when she pulls.</summary>
    public bool Pulls => Call == PullCall.Pull;
}

/// <summary>
/// The judgement of a group before it wakes: the survival layer's live race (<see cref="LosingRace"/>) with each member added as the vitals guard
/// reads it (<see cref="AsTheyCome.With"/>), all on her at once, as ACE's <c>AlertFriendly</c> wakes them together. First each member alone on her from a full bar:
/// one the race reads not lost, while one of its hits puts a full bar under the leave line, is one she cannot beat (<see cref="PullCall.Deadly"/>). The answer is pull, too many (with the count that fits),
/// deadly, losing or unread. Pure. docs/session.md section 200.5.
/// </summary>
public static class PullOnPurpose
{
    /// <summary>The judgement of <paramref name="members"/> (the waker first) against the live race <paramref name="live"/> (see the class).</summary>
    /// <param name="live">The vitals guard's race now, or null when it is not read.</param>
    /// <param name="members">The group's members as the guard reads each (not yet on her).</param>
    /// <param name="fullHealth">Her maximum health, or null when unread: each member is then read alone from her health now.</param>
    public static PullAnswer Decide(LosingRaceInput? live, IReadOnlyList<ComingCreature> members, uint? fullHealth = null)
    {
        ArgumentNullException.ThrowIfNull(members);
        var c = CultureInfo.InvariantCulture;
        var count = members.Count;
        if (live is not { } race)
        {
            return new PullAnswer(PullCall.Unread, 0, count, "the vitals guard's race is not read here: no judgement, so no pull", null);
        }

        var a0 = LosingRace.Forecast(in race);
        if (a0.Lost)
        {
            return new PullAnswer(PullCall.Losing, 0, count, $"the live race reads lost already ({LosingRace.Words(in race, in a0)}): no pull while she is losing; the survival layer's leave answers the race", null);
        }

        if (Deadly(in race, members, fullHealth) is { } deadly)
        {
            return deadly;
        }

        var words = LosingRace.Words(in race, in a0);
        var fits = 0;
        LosingRaceInput? added = null;
        foreach (var m in members)
        {
            if (m.IncomingPerSecond is not { } incoming || m.Health is not { } health || m.KillSeconds is not { } kill)
            {
                return new PullAnswer(PullCall.Unread, fits, count, string.Create(c, $"'{m.Name}' 0x{m.Guid:X8}: its race is not read ({m.Why}): no number to stand on, so no pull ({fits} of {count} read before it)"), added);
            }

            var next = AsTheyCome.With(in race, string.Create(c, $"'{m.Name}' 0x{m.Guid:X8} {incoming:0.#}/s derived, not yet awake"), incoming, m.LargestHit, health, kill, m.Stamina);
            var answer = LosingRace.Forecast(in next);
            if (answer.Lost)
            {
                return new PullAnswer(PullCall.TooMany, fits, count, string.Create(c, $"{fits} of the {count} at once: with '{m.Name}' 0x{m.Guid:X8} too the race reads {LosingRace.Words(in next, in answer)}"), added);
            }

            (race, words, added) = (next, LosingRace.Words(in next, in answer), next);
            fits++;
        }

        var all = new StringBuilder();
        all.Append(c, $"all {count} at once: the race with them reads {words}");
        return new PullAnswer(PullCall.Pull, fits, count, all.ToString(), added);
    }

    /// <summary>The first of <paramref name="members"/> she cannot beat, read as <see cref="Decide"/> reads each alone (a <see cref="PullCall.Deadly"/> answer), or null: the as-they-come rule reads a creature chasing her by it.</summary>
    /// <param name="live">The vitals guard's race now.</param>
    /// <param name="members">The creatures as the guard reads each.</param>
    /// <param name="fullHealth">Her maximum health, or null when not read.</param>
    public static PullAnswer? Unbeatable(in LosingRaceInput live, IReadOnlyList<ComingCreature> members, uint? fullHealth) => Deadly(in live, members, fullHealth);

    /// <summary>
    /// The answer for <paramref name="one"/> alone on her from a full bar, with nothing else on her: <see cref="PullCall.TooMany"/> and <see cref="PullCall.Deadly"/> are one she cannot beat, <see cref="PullCall.Unread"/> says nothing.
    /// </summary>
    public static PullAnswer Alone(in LosingRaceInput live, in ComingCreature one, uint? fullHealth) => Decide(FromAFullBar(in live, fullHealth), [one], fullHealth);

    /// <summary>The race with nobody on her, her bars full and nothing under way.</summary>
    private static LosingRaceInput FromAFullBar(in LosingRaceInput live, uint? fullHealth) => NobodyOnHer(in live) with
    {
        Health = Math.Max(live.Health, fullHealth ?? 0),
        BusySeconds = 0,
        BusyWhy = null,
        HealInFlight = 0,
        WayOutSeconds = live.WayOutAlone,
        Stamina = live.Stamina is { } his ? his with { Now = his.Most, OnHim = default } : null,
    };

    /// <summary>The race <paramref name="live"/> as she stands now, without its attackers and what they did to her.</summary>
    internal static LosingRaceInput NobodyOnHer(in LosingRaceInput live) => live with
    {
        IncomingPerSecond = 0,
        IncomingAllPerSecond = double.NaN,
        IncomingWhy = null,
        BiggestHit = 0,
        TrendPerSecond = null,
        Attackers = 0,
        AttackersHealth = null,
        KillPerSecond = null,
        KillUnknown = null,
        KillDetail = null,
        Each = default,
        Stamina = live.Stamina is { } his ? his with { OnHim = default } : null,
    };

    /// <summary>
    /// The first member she cannot beat, or null: each read alone on her from a full bar (<paramref name="fullHealth"/>, or her health now when that is more), nothing else on her, with the live race's heal, next cast and way out; a death risk
    /// against it (<see cref="RecallWayOut.LeaveLine"/>, its hit counted) that the race does not read lost is one she cannot beat. A member read lost alone, or whose numbers are not read, is left to the group's read.
    /// </summary>
    private static PullAnswer? Deadly(in LosingRaceInput live, IReadOnlyList<ComingCreature> members, uint? fullHealth)
    {
        var c = CultureInfo.InvariantCulture;
        var bare = FromAFullBar(in live, fullHealth);
        foreach (var m in members)
        {
            if (m.IncomingPerSecond is not { } incoming || m.Health is not { } health || m.KillSeconds is not { } kill)
            {
                continue;
            }

            var alone = AsTheyCome.With(in bare, string.Create(c, $"'{m.Name}' 0x{m.Guid:X8} {incoming:0.#}/s derived, alone on her"), incoming, m.LargestHit, health, kill, m.Stamina);
            var answer = LosingRace.Forecast(in alone);
            var line = RecallWayOut.LeaveLine(alone.IncomingPerSecond, alone.BiggestHit, alone.NextCastSeconds, alone.WayOutSeconds, healKeepsUp: false, alone.Stamina); // one hit of its, not yet healed back
            if (alone.Health <= line && !answer.Lost)
            {
                return new PullAnswer(PullCall.Deadly, 0, members.Count, string.Create(c, $"'{m.Name}' 0x{m.Guid:X8} is one she cannot beat: alone on her from a full bar of {alone.Health} the race reads a death risk: its largest hit {m.LargestHit:0} leaves her {answer.SecondsLeft:0.0} s at its {incoming:0.#}/s, under the {answer.SecondsNeeded:0.0} s the next heal and the way out need ({LosingRace.Words(in alone, in answer)})"), alone);
            }
        }

        return null;
    }
}
