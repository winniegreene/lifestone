namespace Lifestone.Client.Session.Casting;

/// <summary>
/// M6 sprint (docs/session.md section 150, <c>m6-cast-wait</c>): each spell's own measured answer time this session, from the cast's send to ACE's answer (its effect, its UseDone, a fizzle), as the Action API saw it. The cast-wait watch reads
/// it in place of a typed 5.0 s: run 11 (2026-11-21) named 59 casts at 5.0 s, 37 of them Vitality Siphon, whose 347 answered casts took 4.35 s on average and 5.91 s at the longest by the action log's <c>ms=</c>; ACE's own cast of it is
/// 3.38 s (<c>tools\fight-sim.ps1 cast "Vitality Siphon"</c>, 2026-11-21: windup 1.838, gesture 0.479, return to ready 1.067) before the turn and the round trip. Engine-free; a new spell allocates its slot once.
/// </summary>
public sealed class CastAnswerMeasure
{
    /// <summary>
    /// The answers of a spell measured before its own longest stands for it (Lifestone's own: a sample size, not a game number). The second answer of a spell is longer than the first half the time, so the longest of a few is a
    /// false alarm's measure; over the sprint's runs 5, 6, 9 and 11 the alarm would have fired 20, 54, 27 and 13 times with ten (the action log's answers replayed in order), against the 5.0 s rule's 8, 62, 191 and 62.
    /// </summary>
    public const int SampleBeforeLongest = 10;

    private readonly Dictionary<uint, (int Count, double Longest)> _bySpell = [];

    /// <summary>Notes one answered cast of <paramref name="spellId"/> that took <paramref name="seconds"/> from its send to its answer.</summary>
    /// <param name="spellId">The spell.</param>
    /// <param name="seconds">The seconds from the send to the answer.</param>
    public void Note(uint spellId, double seconds)
    {
        if (double.IsNaN(seconds) || seconds < 0)
        {
            return;
        }

        var (count, longest) = _bySpell.TryGetValue(spellId, out var known) ? known : (0, 0.0);
        _bySpell[spellId] = (count + 1, Math.Max(longest, seconds));
    }

    /// <summary>
    /// Notes one cast of <paramref name="spellId"/> that ACE ran through to its UseDone 0 <paramref name="seconds"/> after its send: the seconds her hands were committed to it (the turn, the wind-up, the gesture and the recoil,
    /// <c>Player.FinishCast</c>, Player_Magic.cs @95ef426d).
    /// </summary>
    /// <param name="spellId">The spell.</param>
    /// <param name="seconds">The seconds from the send to ACE's UseDone.</param>
    public void NoteFreed(uint spellId, double seconds)
    {
        if (double.IsNaN(seconds) || seconds < 0)
        {
            return;
        }

        var (count, sum) = _freed.TryGetValue(spellId, out var known) ? known : (0, 0.0);
        _freed[spellId] = (count + 1, sum + seconds);
    }

    /// <summary>The casts of <paramref name="spellId"/> measured from the send to ACE's UseDone (<see cref="NoteFreed"/>), and their mean (0 when none).</summary>
    /// <param name="spellId">The spell.</param>
    public (int Count, double Mean) FreedOf(uint spellId) => _freed.TryGetValue(spellId, out var known) && known.Count > 0 ? (known.Count, known.Sum / known.Count) : (0, 0.0);

    private readonly Dictionary<uint, (int Count, double Sum)> _freed = [];

    /// <summary>The answers of <paramref name="spellId"/> measured, and the longest of them (0 when none).</summary>
    /// <param name="spellId">The spell.</param>
    public (int Count, double Longest) Of(uint spellId) => _bySpell.TryGetValue(spellId, out var known) ? known : (0, 0.0);

    /// <summary>
    /// The seconds a cast of <paramref name="spellId"/> may go unanswered before it is unusual: its longest measured answer once <see cref="SampleBeforeLongest"/> are measured; before that the longer of
    /// <paramref name="seed"/> and the longest measured, with <paramref name="seeded"/> true.
    /// </summary>
    /// <param name="spellId">The spell.</param>
    /// <param name="seed">The seconds before the spell is measured.</param>
    /// <param name="seeded">True when the seed stands in (too few answers measured).</param>
    public double LateAfter(uint spellId, double seed, out bool seeded)
    {
        var (count, longest) = Of(spellId);
        seeded = count < SampleBeforeLongest;
        return seeded ? Math.Max(seed, longest) : longest;
    }
}
