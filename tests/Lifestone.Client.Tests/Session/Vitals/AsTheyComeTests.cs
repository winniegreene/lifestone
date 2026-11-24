using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// M6 fight as they come (the owner's ruling of 2026-11-22; docs/session.md section 196): the count she stands for follows the survival layer's own race (<see cref="LosingRace"/>). The numbers are sprint run 10's live ones
/// (<c>cache/m6/sprint/run10/step3-levelup.log</c>): her maximum health 245 (09:02:21.547 UTC, <c>health 149/245</c>); the heal she can sustain 9.4 a second (09:02:21.547) and 15.2 a second (09:14:23.887); the next heal's cast 3.8 s and a
/// largest hit of 11 (09:02:21.547); a Reaper's derived incoming 2.96 a second on her (09:24:50.034: <c>derived 14.8/s on her ... (5 x an attack every 1.11 s, 0.9 hits/s)</c>, 14.8 over 5), its 517 health and her 22.6 s to kill one
/// (09:02:21.547: <c>'Reaper' 0x8000EA4A 517 left ...: 22.6 s</c>). The way out is <see cref="RecallWayOut.Seconds"/>. The simulator's (<c>tools\fight-sim.ps1 matchup 22747 --her Qwinnie --at-once 11</c>, 2026-11-22,
/// <c>cache/m6/sprint/fault-review/reaper-sim-2026-11-22.txt</c>): one Reaper on her 2.65 a second, Frost Arc VII kills one in 18.4 s.
/// </summary>
public sealed class AsTheyComeTests
{
    private const double LiveHeal = 9.4;
    private const double LiveReaperIncoming = 14.8 / 5;
    private const double LiveKillSeconds = 22.6;

    /// <summary>Her at full health on the walk, nothing on her yet: the guard's race reads no incoming.</summary>
    private static LosingRaceInput Walking(double heal = LiveHeal) => new(245, 0, 0, heal, 3.8, RecallWayOut.Seconds) { KillUnknown = "no attacker read on her" };

    private static ComingCreature Reaper(uint n, double metres, double incoming = LiveReaperIncoming, double kill = LiveKillSeconds, bool heard = false) =>
        new(0x8000EA00 + n, "Reaper", metres, heard, incoming, 11, 517, kill, "it chases her (its order to move to her) at 14.1 m/s against her 7.7 m/s");

    /// <summary>Eleven Reapers coming, as at 09:01:52.908 (11 within 38 m at the first bite), at the live numbers.</summary>
    private static List<ComingCreature> Eleven(double incoming = LiveReaperIncoming, double kill = LiveKillSeconds) =>
        [.. Enumerable.Range(0, 11).Select(i => Reaper((uint)i, 38 - (3.3 * i), incoming, kill))];

    /// <summary>
    /// The run 10 shape: with the live heal of 9.4 a second three Reapers' 8.9 a second is held by the heal (the race reads winning: no trend is measured for creatures not yet on her), so she stands for the nearest three as they come; a fourth makes 11.8 a second, her health lasts 74 s above the way out's need
    /// at the net loss of 2.4 a second and the four take 90.4 s to kill: lost, so it and the seven behind it are left to the run. The live leave at 09:02:21.547 was eleven at once.
    /// </summary>
    [Fact]
    public void With_the_live_heal_she_stands_for_the_nearest_three_of_eleven_Reapers_and_leaves_the_rest_to_the_run()
    {
        var coming = Eleven();
        var answer = AsTheyCome.Decide(Walking(), coming);

        Assert.True(answer.Stops);
        Assert.Equal(3, answer.Added);
        Assert.Equal(coming.OrderBy(c => c.Metres).Take(3).Select(c => c.Guid), answer.Stand); // nearest first: they come first
        Assert.Equal(8, answer.Left.Count);
        Assert.StartsWith("3 of the 11 that will catch her are fought as they come (0 heard on her, 3 added to the race); the race with them: winning: her health 245, its trend not measured yet; the heal she can sustain, 9.4/s, holds the incoming 8.9/s", answer.Why, StringComparison.Ordinal);
        Assert.Contains("; with 'Reaper' 0x8000EA07 at 14.9 m too the race reads lost: ", answer.Why, StringComparison.Ordinal);
        Assert.Contains("it and the farther ones are left to the run", answer.Why, StringComparison.Ordinal);
        Assert.NotNull(answer.Race);
        Assert.Equal(3 * LiveReaperIncoming, answer.Race.Value.IncomingPerSecond, 6);
        Assert.Equal(3, answer.Race.Value.Attackers);
        Assert.Equal(3 * 517.0, answer.Race.Value.AttackersHealth!.Value, 6);
        Assert.Equal(3 * 517 / (3 * LiveKillSeconds), answer.Race.Value.KillPerSecond!.Value, 6);
        Assert.False(LosingRace.Decide(answer.Race.Value).Lost);
    }

    /// <summary>
    /// The count follows the live numbers, never a pack size: the heal of 15.2 a second (09:14:23.887) holds five Reapers' 14.8, so five; with the simulator's Reaper (2.65 a second, killed in 18.4 s) at the heal of 9.4, four (the
    /// fourth's race is held: 73.6 s of kills against 156 s her health lasts at the net loss), five lost.
    /// </summary>
    [Fact]
    public void The_count_she_stands_for_follows_her_heal_and_her_kill_rate()
    {
        Assert.Equal(5, AsTheyCome.Decide(Walking(heal: 15.2), Eleven()).Added);
        Assert.Equal(4, AsTheyCome.Decide(Walking(), Eleven(incoming: 2.65, kill: 18.4)).Added);
        Assert.Equal(3, AsTheyCome.Decide(Walking(), Eleven()).Added);
        Assert.Equal(11, AsTheyCome.Decide(Walking(heal: 40), Eleven()).Added); // a heal that holds all eleven stands for all
    }

    /// <summary>A live race already lost (her health 60 under 30 a second, two on her): she stands for none of them; she runs on, and the survival layer's leave answers the race, as before.</summary>
    [Fact]
    public void A_live_race_that_reads_lost_stands_her_for_none()
    {
        var live = new LosingRaceInput(60, 30, 11, LiveHeal, 3.8, RecallWayOut.Seconds) { Attackers = 2, AttackersHealth = 1034, KillPerSecond = 22.9 };
        Assert.True(LosingRace.Decide(live).Lost);

        var answer = AsTheyCome.Decide(live, Eleven());

        Assert.False(answer.Stops);
        Assert.Empty(answer.Stand);
        Assert.Equal(11, answer.Left.Count);
        Assert.StartsWith("the live race reads lost (lost: ", answer.Why, StringComparison.Ordinal);
        Assert.Null(answer.Race);
    }

    /// <summary>
    /// One Reaper already heard on her (its kind on the live race by name) is stood for with the live race; the ones not yet on it are added while the race holds: two more make three, the fourth is lost.
    /// </summary>
    [Fact]
    public void A_heard_one_is_stood_for_on_the_live_race_and_the_others_are_added_to_it()
    {
        var live = new LosingRaceInput(245, LiveReaperIncoming, 11, LiveHeal, 3.8, RecallWayOut.Seconds) { Attackers = 1, AttackersHealth = 517, KillPerSecond = 517 / LiveKillSeconds };
        var coming = new List<ComingCreature> { Reaper(0, 2.6, heard: true), Reaper(1, 9.9), Reaper(2, 16.3), Reaper(3, 17.8) };

        var answer = AsTheyCome.Decide(live, coming);

        Assert.Equal(2, answer.Added);
        Assert.Equal([0x8000EA00u, 0x8000EA01u, 0x8000EA02u], answer.Stand);
        Assert.Equal([0x8000EA03u], answer.Left);
        Assert.StartsWith("3 of the 4 that will catch her are fought as they come (1 heard on her, 2 added to the race)", answer.Why, StringComparison.Ordinal);
    }

    /// <summary>A creature whose numbers the guard cannot read (no facts, no health known) is no kill she can count on: the count ends there, and it and the farther ones are left to the run.</summary>
    [Fact]
    public void A_creature_whose_race_is_not_read_ends_the_count()
    {
        var unread = new ComingCreature(0x8000EB00, "Stranger", 12, false, null, 0, null, null, "no facts in any profile");
        var answer = AsTheyCome.Decide(Walking(), [Reaper(0, 5), unread, Reaper(2, 20)]);

        Assert.Equal(1, answer.Added);
        Assert.Equal([0x8000EA00u], answer.Stand);
        Assert.Equal([0x8000EB00u, 0x8000EA02u], answer.Left);
        Assert.Contains("'Stranger' 0x8000EB00 at 12.0 m: its race is not read (no facts in any profile)", answer.Why, StringComparison.Ordinal);
    }

    /// <summary>The race with one more creature: its incoming and health added, the kill side's damage a second their health over their kill seconds, the largest hit the larger, no measured trend.</summary>
    [Fact]
    public void The_race_with_one_more_adds_its_incoming_health_and_kill_seconds()
    {
        var one = AsTheyCome.With(Walking() with { TrendPerSecond = 1.5, BiggestHit = 4 }, "'Reaper'", LiveReaperIncoming, 11, 517, LiveKillSeconds);
        Assert.Equal(LiveReaperIncoming, one.IncomingPerSecond, 6);
        Assert.Equal(11.0, one.BiggestHit, 6);
        Assert.Null(one.TrendPerSecond);
        Assert.Equal(1, one.Attackers);
        Assert.Equal(517.0, one.AttackersHealth!.Value, 6);
        Assert.Equal(517 / LiveKillSeconds, one.KillPerSecond!.Value, 6);
        Assert.Null(one.KillUnknown);
        Assert.Equal("'Reaper'", one.IncomingWhy);

        var never = AsTheyCome.With(Walking(), "'Wisp'", 3, 5, 100, double.PositiveInfinity); // her bolts land on none of it
        Assert.Null(never.AttackersHealth);
        Assert.Null(never.KillPerSecond);
        Assert.Equal("her bolts land on none of them", never.KillUnknown);
    }
}
