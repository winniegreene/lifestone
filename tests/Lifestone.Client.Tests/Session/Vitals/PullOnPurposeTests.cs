using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// The judgement of a group before it wakes (<see cref="PullOnPurpose"/>) on the survival layer's own race. The numbers are the fight-as-they-come
/// tests' (<see cref="AsTheyComeTests"/>), sprint run 10's live ones (<c>cache/m6/sprint/run10/step3-levelup.log</c>): her maximum health 245, the heal she can sustain 9.4 a second, the next heal's cast 3.8 s, a largest hit of 11; a
/// Reaper's derived incoming 2.96 a second on her, its 517 health and her 22.6 s to kill one.
/// </summary>
public sealed class PullOnPurposeTests
{
    private const double LiveHeal = 9.4;
    private const double LiveReaperIncoming = 14.8 / 5;
    private const double LiveKillSeconds = 22.6;

    private static LosingRaceInput Walking(double heal = LiveHeal) => new(245, 0, 0, heal, 3.8, RecallWayOut.Seconds) { KillUnknown = "no attacker read on her" };

    private static ComingCreature Reaper(uint n, double? incoming = LiveReaperIncoming, double? kill = LiveKillSeconds) =>
        new(0x8000EA00 + n, "Reaper", 30 + n, false, incoming, 11, 517, kill, "asleep: it wakes with the group's call");

    private static List<ComingCreature> Group(int count) => [.. Enumerable.Range(0, count).Select(i => Reaper((uint)i))];

    /// <summary>Three Reapers at once are held by the live heal (8.9 a second under 9.4): the group of three is pulled; the race carries all three.</summary>
    [Fact]
    public void A_group_the_race_holds_at_once_is_pulled()
    {
        var answer = PullOnPurpose.Decide(Walking(), Group(3));

        Assert.True(answer.Pulls);
        Assert.Equal(PullCall.Pull, answer.Call);
        Assert.Equal(3, answer.Fits);
        Assert.Equal(3, answer.Count);
        Assert.StartsWith("all 3 at once: the race with them reads winning", answer.Why, StringComparison.Ordinal);
        Assert.NotNull(answer.Race);
        Assert.Equal(3, answer.Race.Value.Attackers);
        Assert.Equal(3 * LiveReaperIncoming, answer.Race.Value.IncomingPerSecond, 6);
        Assert.False(LosingRace.Decide(answer.Race.Value).Lost);
    }

    /// <summary>A fourth makes the race lost (as the as-they-come rule reads it): the group of four is too many; three fit.</summary>
    [Fact]
    public void A_group_one_more_than_the_race_holds_is_too_many_and_the_count_that_fits_is_named()
    {
        var answer = PullOnPurpose.Decide(Walking(), Group(4));

        Assert.False(answer.Pulls);
        Assert.Equal(PullCall.TooMany, answer.Call);
        Assert.Equal(3, answer.Fits);
        Assert.Equal(4, answer.Count);
        Assert.StartsWith("3 of the 4 at once: with 'Reaper' 0x8000EA03 too the race reads lost: ", answer.Why, StringComparison.Ordinal);
        Assert.Equal(AsTheyCome.Decide(Walking(), Group(4)).Added, answer.Fits); // the same count the as-they-come rule stands for
    }

    /// <summary>The count follows the live numbers: the heal of 15.2 a second (run 10, 09:14:23.887 UTC) holds five.</summary>
    [Fact]
    public void The_count_follows_her_heal()
    {
        Assert.Equal(PullCall.Pull, PullOnPurpose.Decide(Walking(heal: 15.2), Group(5)).Call);
        Assert.Equal(5, PullOnPurpose.Decide(Walking(heal: 15.2), Group(6)).Fits);
    }

    /// <summary>The live race lost already (her health 60 under 30 a second, two on her): no pull while she is losing.</summary>
    [Fact]
    public void No_pull_while_the_live_race_reads_lost()
    {
        var live = new LosingRaceInput(60, 30, 11, LiveHeal, 3.8, RecallWayOut.Seconds) { Attackers = 2, AttackersHealth = 1034, KillPerSecond = 22.9 };
        Assert.True(LosingRace.Decide(live).Lost);

        var answer = PullOnPurpose.Decide(live, Group(1));

        Assert.Equal(PullCall.Losing, answer.Call);
        Assert.Equal(0, answer.Fits);
        Assert.StartsWith("the live race reads lost already (lost: ", answer.Why, StringComparison.Ordinal);
        Assert.Null(answer.Race);
    }

    /// <summary>No race read, or a member whose numbers are not read: no judgement, so no pull, named.</summary>
    [Fact]
    public void An_unread_race_or_member_is_no_pull()
    {
        var none = PullOnPurpose.Decide(null, Group(2));
        Assert.Equal(PullCall.Unread, none.Call);
        Assert.Equal("the vitals guard's race is not read here: no judgement, so no pull", none.Why);

        var unread = PullOnPurpose.Decide(Walking(), [Reaper(0), Reaper(1, kill: null)]);
        Assert.Equal(PullCall.Unread, unread.Call);
        Assert.Equal(1, unread.Fits);
        Assert.StartsWith("'Reaper' 0x8000EA01: its race is not read (asleep: it wakes with the group's call): no number to stand on, so no pull (1 of 2 read before it)", unread.Why, StringComparison.Ordinal);
    }
}
