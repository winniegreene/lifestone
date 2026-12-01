using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.Session.Casting;

/// <summary>
/// The cast cycle (docs/session.md section 56, "The cast cycle"): each spell's seconds from its first send to her next first send, counted only for a cast that landed on its first try and was followed at once. Try 5 r1
/// (cache/m6/sprint/run-fresh-r1/step3-levelup.log): back to back, Flame Bolt VI ran 3.45 s from send to send and Fire Vulnerability Other VI 5.05 s, while the opener's own report charged the debuff 6.01 s; the picker
/// compared that against a bolt's fixed estimate. One measure for every spell.
/// </summary>
public sealed class CastCycleMeterTests
{
    private const uint Bolt = 85, Vuln = 1108;

    [Fact]
    public void A_clean_cast_followed_at_once_is_measured_from_send_to_send_and_the_mean_waits_for_three()
    {
        var m = CastCycleMeter.For(new GameState());
        var t = 0.0;
        for (var i = 0; i < 3; i++)
        {
            m.Sent(Bolt, t);
            m.Ended(Bolt, clean: true, t + 2.4);
            t += 3.5; // the next send 1.1 s after the end: over the bound, not counted
        }

        Assert.False(m.TryMean(Bolt, out _, out var none));
        Assert.Equal(0, none);

        for (var i = 0; i < 4; i++)
        {
            m.Sent(Bolt, t);
            m.Ended(Bolt, clean: true, t + 3.0);
            t += 3.4; // 0.4 s after the end: back to back
        }

        m.Sent(Vuln, t);
        Assert.True(m.TryMean(Bolt, out var mean, out var count));
        Assert.Equal(4, count);
        Assert.Equal(3.4, mean, 6);

        // the same cycles with their squares, for a mean with its error; a spell never measured has none
        Assert.True(m.TryMoments(Bolt, out var n, out var sum, out var squares));
        Assert.Equal(4, n);
        Assert.Equal(4 * 3.4, sum, 6);
        Assert.Equal(4 * 3.4 * 3.4, squares, 6);
        Assert.False(m.TryMoments(Vuln, out _, out _, out _));
    }

    [Fact]
    public void A_cast_whose_end_comes_after_the_next_send_counts_once_its_end_says_clean_and_a_retried_cast_never_counts()
    {
        var m = CastCycleMeter.For(new GameState());
        var t = 0.0;
        for (var i = 0; i < 3; i++)
        {
            m.Sent(Vuln, t);
            m.Sent(Bolt, t + 5.1); // the fight went on before the debuff's proof was read
            m.Ended(Vuln, clean: true, t + 6.0);
            m.Ended(Bolt, clean: false, t + 8.0); // a bolt that fizzled first: never counted
            t += 20;
        }

        Assert.True(m.TryMean(Vuln, out var vuln, out _));
        Assert.Equal(5.1, vuln, 6);
        Assert.False(m.TryMean(Bolt, out _, out var bolts));
        Assert.Equal(0, bolts);
    }

    [Fact]
    public void The_meter_is_one_per_session()
    {
        var state = new GameState();
        Assert.Same(CastCycleMeter.For(state), CastCycleMeter.For(state));
        Assert.NotSame(CastCycleMeter.For(state), CastCycleMeter.For(new GameState()));
    }
}
