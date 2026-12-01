using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Casting;

/// <summary>
/// Each spell's measured cast cycle, one per session: the seconds from a cast's first send to her next cast's first send, counted only when the cast landed on its first try and the next cast followed at once
/// (<see cref="BackToBackSeconds"/>). That is what a cast costs her before she can cast again, the same measure for a bolt and a debuff. Fed by <see cref="CastAttempt"/>; the fight's picker reads it
/// (docs/session.md section 56, "The cast cycle").
/// </summary>
public sealed class CastCycleMeter
{
    /// <summary>
    /// The most seconds between a cast's end and the next cast's first send for the pair to count as back to back. Lifestone's own bound: in try 5 r1 a bolt's next send waited 0.12 s on average for her hands
    /// (cache/m6/sprint/run-fresh-r1/step3-levelup.log, the "waits ... for her hands" lines).
    /// </summary>
    public const double BackToBackSeconds = 1.0;

    /// <summary>The casts of a spell measured before its mean is used.</summary>
    public const int MinCasts = 3;

    private static readonly ConditionalWeakTable<GameState, CastCycleMeter> PerSession = new();

    private readonly Dictionary<uint, (double Sum, double Squares, int Count)> _cycles = new();
    private uint _spell;
    private double _sent = double.NaN;
    private double _ended = double.NaN;
    private bool _clean;
    private (uint Spell, double Seconds)? _pending; // a next send that came before this cast's end: counted once the end says it was clean

    /// <summary>The session's meter.</summary>
    /// <param name="state">The session's read model.</param>
    public static CastCycleMeter For(GameState state) => PerSession.GetOrCreateValue(state ?? throw new ArgumentNullException(nameof(state)));

    /// <summary>A cast's first send at <paramref name="now"/>; the cast before it is measured when it qualifies.</summary>
    /// <param name="spell">The spell sent.</param>
    /// <param name="now">The session clock.</param>
    public void Sent(uint spell, double now)
    {
        if (_spell != 0 && now > _sent)
        {
            if (double.IsNaN(_ended))
            {
                _pending = (_spell, now - _sent); // the fight went on before the cast's end was read: counted at that end
            }
            else if (_clean && now - _ended <= BackToBackSeconds)
            {
                Add(_spell, now - _sent);
            }
        }

        (_spell, _sent, _ended, _clean) = (spell, now, double.NaN, false);
    }

    /// <summary>A cast's end: <paramref name="clean"/> when it landed on its first try.</summary>
    /// <param name="spell">The spell.</param>
    /// <param name="clean">True when it landed on its first try.</param>
    /// <param name="now">The session clock.</param>
    public void Ended(uint spell, bool clean, double now)
    {
        if (_pending is { } p && p.Spell == spell)
        {
            if (clean)
            {
                Add(p.Spell, p.Seconds);
            }

            _pending = null;
            return;
        }

        if (spell == _spell)
        {
            (_ended, _clean) = (now, clean);
        }
    }

    /// <summary>True with the mean cycle of <paramref name="spell"/> once <see cref="MinCasts"/> are measured.</summary>
    /// <param name="spell">The spell.</param>
    /// <param name="seconds">The mean.</param>
    /// <param name="count">The casts measured.</param>
    public bool TryMean(uint spell, out double seconds, out int count)
    {
        (seconds, count) = _cycles.TryGetValue(spell, out var c) && c.Count > 0 ? (c.Sum / c.Count, c.Count) : (0, 0);
        return count >= MinCasts;
    }

    /// <summary>The cycles of <paramref name="spell"/> measured so far, for a mean with its error (<see cref="Rating.Calibration.Cycle"/>): their count, their sum and their sum of squares. False with none.</summary>
    public bool TryMoments(uint spell, out int count, out double sum, out double sumOfSquares)
    {
        (count, sum, sumOfSquares) = _cycles.TryGetValue(spell, out var c) ? (c.Count, c.Sum, c.Squares) : (0, 0, 0);
        return count > 0;
    }

    /// <summary>The meter for the log: each spell's mean and count.</summary>
    public override string ToString() => string.Join(", ", _cycles.Select(kv => string.Create(CultureInfo.InvariantCulture, $"{kv.Key} {kv.Value.Sum / kv.Value.Count:0.00} s x{kv.Value.Count}")));

    private void Add(uint spell, double seconds)
    {
        if (seconds <= 0 || seconds > 30)
        {
            return; // not a cast's cycle: a pause or a clock jump
        }

        var c = _cycles.TryGetValue(spell, out var v) ? v : (0, 0, 0);
        _cycles[spell] = (c.Sum + seconds, c.Squares + (seconds * seconds), c.Count + 1);
    }
}
