using System.Globalization;
using Lifestone.FightSim;

namespace Lifestone.Client.Tests.Tools;

/// <summary>
/// The reader of a live run's log for the rating's check (docs/rating.md, "Accuracy", L5; <c>tools/fight-sim/LiveLog.cs</c>, plain C#, compiled here): what a kill's seconds are, the crowd on her over it, and what its
/// first decision read. The lines are made up in the fight's own shapes; the real logs are read by <c>tools\fight-sim.ps1 rate-check --live-run</c>.
/// </summary>
public sealed class LiveLogTests
{
    private const string Near = "8000A001";
    private const string Far = "8000A002";
    private const string Third = "8000A003";

    private static string At(double second, string text) =>
        new DateTime(2026, 11, 30, 19, 0, 0, DateTimeKind.Utc).AddSeconds(second).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) + " INFO  " + text;

    private static string Policy(double second, string attackers) => At(second, $"[fight] vitals policy: bolt (no fill is due): health 196/196; attackers {attackers}; target 400 next bolt kills 0 %");

    private static string Decide(double second, string spell, string guid, int health, string source) =>
        At(second, $"[fight] decide: {spell} on Tusker Guard 0x{guid} (health {health} % {source}, 2.4 m) | scores (all-in s): Flame Bolt V=10.2; | chosen Bolt");

    private static string Bolt(double second, string guid) => At(second, $"[cast] fight bolt: try 1 Flame Bolt V (84) at 0x{guid}, level 5 of 7, mana 300 of up to 25 (Bolt, Automation)");

    private static string Opener(double second, string guid) => At(second, $"[cast] fight opener: try 1 Fire Vulnerability Other V (1107) at 0x{guid}, level 5 of 8, mana 300 of up to 50 (Opener, Automation)");

    private static string Drain(double second, string guid) => At(second, $"[cast] fight drain: try 1 Drain Health Other I (1237) at 0x{guid}, level 1 of 7, mana 300 of up to 40 (Utility, Automation)");

    private static string Kill(double second, int n) => At(second, $"[fight] kill {n}: casts=2 (You slay Tusker Guard!)");

    [Fact]
    public void A_kills_seconds_are_her_casts_at_it_and_its_crowd_is_the_fights_reads_at_those_casts()
    {
        var log = LiveLogReader.Parse(
        [
            Policy(0, "unread"),
            Decide(0, "Fire Vulnerability Other V", Far, 100, "unknown"),
            Opener(0, Far),
            Policy(4, "2"),
            Decide(4, "Flame Bolt V", Far, 100, "queried"),
            Bolt(4, Far),
            At(6.5, "[fight] miss: the bolt was resisted 0.23 s after the cast; the wait ends (misses in a row 1)"),
            Policy(7, "3"),
            Bolt(7, Far),
            Kill(10, 1),
        ]);

        var kill = Assert.Single(log.Kills);
        Assert.Equal("Tusker Guard", kill.Kind);
        Assert.Equal((2, 1), (kill.Bolts, kill.Openers));
        Assert.Equal(10, kill.CastSeconds, 6);
        Assert.Equal(4, kill.OpenerSeconds, 6);
        Assert.Equal(2.5, kill.Attackers, 6); // the opener's read was "unread": the two bolts' reads stand
        Assert.Equal(3, kill.Crowd);
        Assert.Equal(1, kill.Unanswered);
        Assert.Equal((100, "unknown", true), (kill.FirstHealth, kill.FirstSource, kill.FirstUncast));
        Assert.False(kill.HurtUncast);
        Assert.Equal(0, log.CutShort);
    }

    [Fact]
    public void A_loot_step_or_a_walk_the_fight_begins_ends_a_casts_seconds()
    {
        var log = LiveLogReader.Parse(
        [
            Policy(0, "1"),
            Decide(0, "Fire Vulnerability Other V", Far, 100, "unknown"),
            Opener(0, Far),
            At(5, "[fight] loot: the corpse 0x8000A0FF of 'Tusker Guard' is 2.4 m away, beyond reach (2 m) (los=yes): the Use goes"),
            Policy(65, "1"),
            Bolt(65, Far),
            At(69, "[fight] walking: purpose=seen (a living Tusker Guard 0x8000A003 in 0x5A4801D6, 20 m on the room graph)"),
            Policy(72, "1"),
            Bolt(72, Far),
            Kill(75, 1),
        ]);

        var kill = Assert.Single(log.Kills);
        Assert.Equal(5 + 4 + 3, kill.CastSeconds, 6);
        Assert.Equal(5, kill.OpenerSeconds, 6);
        Assert.Equal(75, kill.WallSeconds, 6);
        Assert.Equal(2, log.CutShort);
        Assert.Equal(60 + 3, log.CutSeconds, 6);
        Assert.Equal(1, kill.Crowd);
    }

    [Fact]
    public void A_first_decision_on_a_modelled_health_with_no_cast_at_the_creature_is_named_and_her_own_drain_is_not()
    {
        var log = LiveLogReader.Parse(
        [
            // a bolt at the far one; the fight's model takes its hit off the near one, which she has cast nothing at
            Policy(0, "1"),
            Decide(0, "Flame Bolt V", Far, 100, "queried"),
            Bolt(0, Far),
            Policy(3, "1"),
            Decide(3, "Flame Bolt V", Near, 56, "modelled"),
            Bolt(3, Near),
            Kill(6, 1),

            // her own drain at a third one before her first bolt at it: its lower health is hers
            Drain(7, Third),
            Policy(10, "unread"),
            Decide(10, "Flame Bolt V", Third, 80, "modelled"),
            Bolt(10, Third),
            Kill(13, 2),
        ]);

        Assert.Equal(2, log.Kills.Count);
        var (near, third) = (log.Kills[0], log.Kills[1]);
        Assert.True(near.HurtUncast);
        Assert.Equal((56, 0, 0, 1), (near.FirstHealth, near.DrainsBefore, near.Openers, near.Crowd));
        Assert.False(third.HurtUncast);
        Assert.Equal((80, 1, 0), (third.FirstHealth, third.DrainsBefore, third.Crowd));
    }

    public static TheoryData<double, int> Crowds() => new()
    {
        { double.NaN, 0 },
        { 1, 1 },
        { 1.49, 1 },
        { 1.5, 2 },
        { 2.49, 2 },
        { 2.5, 3 },
        { 6, 3 },
    };

    [Theory]
    [MemberData(nameof(Crowds))]
    public void The_crowd_is_one_two_or_three_and_more(double attackers, int crowd) =>
        Assert.Equal(crowd, new LiveKill("Tusker Guard", 1, 0, 3, 3, attackers, 0, 0, 0, null, null, false).Crowd);
}
