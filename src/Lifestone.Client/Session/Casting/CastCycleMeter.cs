using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Casting;

/// <summary>
/// Each spell's measured cast cycle, one per session: the seconds from a cast's first send to her next cast's first send, counted only when the cast landed on its first try and the next cast followed at once
/// (<see cref="BackToBackSeconds"/>). That is what a cast costs her before she can cast again, the same measure for a bolt and a debuff. Fed by <see cref="CastAttempt"/>; the one owner of a bolt's seconds, which every
/// site that prices a bolt asks (docs/session.md section 56, "The cast cycle").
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

    /// <summary>
    /// The seconds of a bolt before any is measured, the meter's seed: the D89 estimate, the bolt's gesture (<see cref="Mage.WarSpellData.EffectSeconds"/> of <see cref="Mage.WarKind.Bolt"/>) and the war pick's cast overhead
    /// (<see cref="Mage.WarPickSettings.CastOverheadSeconds"/>). It leaves out FinishCast's wait, which a measured cycle holds.
    /// </summary>
    public static double BoltSeed { get; } = BoltSeedWith(new Mage.WarPickSettings().CastOverheadSeconds);

    /// <summary>The bolt's gesture and <paramref name="overheadSeconds"/>: <see cref="BoltSeed"/> with a war pick's own overhead, for the picker's estimates.</summary>
    /// <param name="overheadSeconds">A war pick's cast overhead (<see cref="Mage.WarPickSettings.CastOverheadSeconds"/>).</param>
    public static double BoltSeedWith(double overheadSeconds) => Mage.WarSpellData.EffectSeconds(Mage.WarKind.Bolt) + overheadSeconds;

    /// <summary>
    /// A bolt's seed at <paramref name="level"/>: the ladder's row (<see cref="Grounds.LadderVitalsPolicy.CastSecondsBolt"/>, measured send to the projectile), else <see cref="BoltSeed"/> when the ladder has none. The answer
    /// offline, where no cast is measured (the fight simulator).
    /// </summary>
    /// <param name="rules">The ladder's vitals policy.</param>
    /// <param name="level">The bolt's level, I first.</param>
    public static double BoltSeedAt(Grounds.LadderVitalsPolicy rules, int level)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return rules.CastSecondsBolt.Count > 0 ? rules.BoltSeconds(level) : BoltSeed;
    }

    /// <summary>
    /// The seconds one cast of the bolt <paramref name="spell"/> takes her, the one answer for a bolt priced at a level (the vitals policy, the approach crossing): its own measured cycle once <see cref="MinCasts"/> of it are
    /// measured; else her War Magic's cycle pooled (<see cref="BoltSeconds(Func{uint, bool}, out bool, out int)"/>) once <see cref="MinCasts"/> are; else <paramref name="seed"/>. The ladder's row is not her cycle: it was
    /// measured send to the projectile, and Ilservian's Flame's cycle measured 3.21 s over 426 casts against the row's 4.31 (cache/m6/sprint/run-fresh-m6r6/one-window.log, 02:24:28.963).
    /// </summary>
    /// <param name="spell">The bolt.</param>
    /// <param name="isBolt">True for a spell the pool counts (her War Magic).</param>
    /// <param name="seed">The answer before any is measured (<see cref="BoltSeedAt"/>).</param>
    /// <param name="from">Which of the three answered.</param>
    /// <param name="count">The cycles behind a measured answer; 0 for the seed.</param>
    public double BoltSecondsFor(uint spell, Func<uint, bool> isBolt, double seed, out BoltCycleFrom from, out int count)
    {
        if (TryMean(spell, out var own, out count))
        {
            from = BoltCycleFrom.Spell;
            return own;
        }

        var pooled = BoltSeconds(isBolt, out var measured, out count);
        (from, count) = measured ? (BoltCycleFrom.Pooled, count) : (BoltCycleFrom.Seed, 0);
        return measured ? pooled : seed;
    }

    /// <summary>
    /// <see cref="BoltSecondsFor"/> in the session of <paramref name="state"/>, seeded by the ladder's row at <paramref name="level"/> (<see cref="BoltSeedAt"/>); the seed
    /// with no session.
    /// </summary>
    /// <param name="state">The session's read model, or null offline.</param>
    /// <param name="spell">The bolt.</param>
    /// <param name="level">Its level, I first.</param>
    /// <param name="rules">The ladder's vitals policy.</param>
    /// <param name="isBolt">True for a spell the pool counts (her War Magic).</param>
    /// <param name="from">Which answered.</param>
    /// <param name="count">The cycles behind a measured answer.</param>
    public static double BoltSecondsAt(GameState? state, uint spell, int level, Grounds.LadderVitalsPolicy rules, Func<uint, bool> isBolt, out BoltCycleFrom from, out int count)
    {
        var seed = BoltSeedAt(rules, level);
        if (state is null)
        {
            (from, count) = (BoltCycleFrom.Seed, 0);
            return seed;
        }

        return For(state).BoltSecondsFor(spell, isBolt, seed, out from, out count);
    }

    /// <summary>The words for a bolt's seconds and where they came from, for the log lines of the sites that price a bolt.</summary>
    /// <param name="spellName">The bolt's name.</param>
    /// <param name="seconds">The answer.</param>
    /// <param name="from">Which answered.</param>
    /// <param name="count">The cycles behind it.</param>
    /// <param name="seed">The seed it stands beside.</param>
    public static string Words(string spellName, double seconds, BoltCycleFrom from, int count, double seed) => from switch
    {
        BoltCycleFrom.Spell => string.Create(CultureInfo.InvariantCulture, $"{spellName}'s measured cast cycle {seconds:0.00} s over {count} cast(s), not the ladder's {seed:0.00} s"),
        BoltCycleFrom.Pooled => string.Create(CultureInfo.InvariantCulture, $"her War Magic's measured cast cycle {seconds:0.00} s over {count} cast(s) ({spellName} is not measured yet), not the ladder's {seed:0.00} s"),
        _ => string.Create(CultureInfo.InvariantCulture, $"the ladder's {seconds:0.00} s for {spellName} until {MinCasts} casts are measured"),
    };

    /// <summary>
    /// The seconds a bolt takes her: the mean cycle of the spells <paramref name="isBolt"/> names, pooled, once <see cref="MinCasts"/> of them are measured; else <see cref="BoltSeed"/>. The answer for a reader that prices no one
    /// bolt (the vitals guard's race, the target switch, her sheet's fallback); a bolt of a known level asks <see cref="BoltSecondsAt"/>.
    /// </summary>
    /// <param name="isBolt">True for a spell that counts (her War Magic).</param>
    /// <param name="measured">True when the answer is measured.</param>
    /// <param name="count">The cycles pooled.</param>
    public double BoltSeconds(Func<uint, bool> isBolt, out bool measured, out int count)
    {
        ArgumentNullException.ThrowIfNull(isBolt);
        var sum = 0.0;
        count = 0;
        foreach (var (spell, c) in _cycles)
        {
            if (isBolt(spell))
            {
                (sum, count) = (sum + c.Sum, count + c.Count);
            }
        }

        measured = count >= MinCasts;
        return measured ? sum / count : BoltSeed;
    }

    /// <summary>The seconds a bolt takes her in the session of <paramref name="state"/> (<see cref="BoltSeconds(Func{uint, bool}, out bool, out int)"/>); <see cref="BoltSeed"/> with no session (the fight simulator, offline).</summary>
    /// <param name="state">The session's read model, or null offline.</param>
    /// <param name="isBolt">True for a spell that counts (her War Magic).</param>
    /// <param name="measured">True when the answer is measured.</param>
    public static double BoltSecondsOf(GameState? state, Func<uint, bool> isBolt, out bool measured)
    {
        measured = false;
        return state is null ? BoltSeed : For(state).BoltSeconds(isBolt, out measured, out _);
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

/// <summary>Which answer <see cref="CastCycleMeter.BoltSecondsFor"/> gave: the bolt's own measured cycle, her War Magic's pooled, or the seed.</summary>
public enum BoltCycleFrom
{
    /// <summary>The bolt's own measured cycle.</summary>
    Spell,

    /// <summary>Her War Magic's measured cycle, pooled.</summary>
    Pooled,

    /// <summary>The seed: no cycle measured.</summary>
    Seed,
}
