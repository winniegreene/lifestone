using Lifestone.FightSim;

namespace Lifestone.Client.Tests.Tools;

/// <summary>
/// A creature's damage on her read as Dora's measure reads a live log (docs/fight-sim.md, "Damage on her as the measure reads it"): <c>tools/fight-sim/MeasuredDamage.cs</c>, compiled into this
/// project too. The figures are the test's own, not the game's.
/// </summary>
public sealed class MeasuredDamageTests
{
    /// <summary>A creature that strikes for 1 every 2 s from 0 s, in fight 0 of a 60 s sample.</summary>
    private static readonly LoggedBlow[] Every2s = [.. Enumerable.Range(0, 30).Select(i => new LoggedBlow(0, 2.0 * i, true, 1))];

    /// <summary>
    /// The span starts on a damage line and leaves it out, so a span of a few attacks reads under the creature's rate of 0.5 a second: 3 s holds the 2 s strike alone, 1/3; 4 s holds two, 1/2;
    /// 5 s two, 2/5. Over the three, 5 over 12 s.
    /// </summary>
    [Theory]
    [InlineData(new[] { 3.0 }, 1.0 / 3)]
    [InlineData(new[] { 4.0 }, 0.5)]
    [InlineData(new[] { 5.0 }, 0.4)]
    [InlineData(new[] { 3.0, 4.0, 5.0 }, 5.0 / 12)]
    public void A_span_starts_on_a_damage_line_and_counts_the_damage_after_it(double[] spans, double perSecond)
    {
        var read = MeasuredDamage.Read(Every2s, 60, spans);

        Assert.Equal(perSecond, read.PerSecond, 9);
        Assert.Equal(spans.Length, read.Pairs);
        Assert.Equal(0, read.LeftOut);
    }

    /// <summary>
    /// An attack with no damage line (an evade, a resisted spell, a debuff) does not start a span, but its damage after the start counts (a debuff's is 0); a hit for 0 prints a line and starts it.
    /// A fight with no line gives no span, and a span past the fight's end is left out.
    /// </summary>
    [Fact]
    public void Only_a_damage_line_starts_a_span_and_a_span_past_the_fight_is_left_out()
    {
        LoggedBlow[] blows =
        [
            new(0, 0.5, false, 0), // an evade
            new(0, 1.0, true, 0), // a hit for 0: the span's start
            new(0, 2.0, true, 3),
            new(0, 2.5, false, 0), // a resisted spell
            new(0, 3.5, true, 4), // past the 2 s span
            new(1, 1.0, false, 0), // fight 1 prints no line
            new(2, 9.0, true, 5), // fight 2 starts at 9 s: a 2 s span runs past its 10 s
        ];

        var read = MeasuredDamage.Read(blows, 10, [2.0]);

        Assert.Equal(1.5, read.PerSecond, 9);
        Assert.Equal(1, read.Pairs);
        Assert.Equal(1, read.LeftOut);
    }
}
