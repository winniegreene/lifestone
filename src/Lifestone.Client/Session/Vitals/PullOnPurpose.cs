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
/// reads it (<see cref="AsTheyCome.With"/>), all on her at once, as ACE's <c>AlertFriendly</c> wakes them together. The answer is pull, too many (with
/// the count that fits), losing or unread. Pure. docs/session.md section 200.5.
/// </summary>
public static class PullOnPurpose
{
    /// <summary>The judgement of <paramref name="members"/> (the waker first) against the live race <paramref name="live"/> (see the class).</summary>
    /// <param name="live">The vitals guard's race now, or null when it is not read.</param>
    /// <param name="members">The group's members as the guard reads each (not yet on her).</param>
    public static PullAnswer Decide(LosingRaceInput? live, IReadOnlyList<ComingCreature> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var c = CultureInfo.InvariantCulture;
        var count = members.Count;
        if (live is not { } race)
        {
            return new PullAnswer(PullCall.Unread, 0, count, "the vitals guard's race is not read here: no judgement, so no pull", null);
        }

        var a0 = LosingRace.Decide(in race);
        if (a0.Lost)
        {
            return new PullAnswer(PullCall.Losing, 0, count, $"the live race reads lost already ({LosingRace.Words(in race, in a0)}): no pull while she is losing; the survival layer's leave answers the race", null);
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

            var next = AsTheyCome.With(in race, string.Create(c, $"'{m.Name}' 0x{m.Guid:X8} {incoming:0.#}/s derived, not yet awake"), incoming, m.LargestHit, health, kill);
            var answer = LosingRace.Decide(in next);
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
}
