using Lifestone.FightSim;

namespace Lifestone.Client.Tests.Tools;

/// <summary>
/// A kill's two ends in the simulator (docs/fight-sim.md, "The kill"): <c>tools/fight-sim/KillEnds.cs</c>, compiled into this project too. The geometry is ACE's placing of a projectile
/// (WorldObject_Magic.cs:1569-1600 @95ef426d, CalculateProjectileOrigins) and its strike at the target's radius; the kill drops the last cast's FinishCast wait (Player_Magic.cs:982) for its flight.
/// </summary>
public sealed class KillEndsTests
{
    /// <summary>A projectile of radius 0.1 m at 15 m/s from a caster of radius 0.5 m (setup radius 0.6 m) at a target of radius 0.5 m (setup radius 0.6 m), no forward offset of its own.</summary>
    private static readonly ProjectileGeometry Bolt = new(CreateOffsetY: 0, HerRadius: 0.5, HerReach: 0.6, ProjectileRadius: 0.1, TargetRadius: 0.5, TargetReach: 0.6, Speed: 15);

    [Theory]
    [InlineData(0.0, 0.0)] // contact: no flight
    [InlineData(1.5, 0.3)] // a cylinder distance of 0.3 m (under 0.6): made her radius and its own ahead of her, 0.6 m, and it strikes 0.6 m short of the centre
    [InlineData(1.79, 0.59)] // just under the 0.6 m cylinder distance
    [InlineData(1.85, 0.05)] // at a cylinder distance of 0.65 m the origin is twice her radius and its own ahead, 1.2 m
    [InlineData(10.0, 8.2)] // 10 less the 1.2 m origin, its 0.1 m and the target's 0.5 m
    [InlineData(25.5, 23.7)]
    public void The_flight_runs_from_ACE_s_origin_to_the_target_s_radius(double distance, double metres)
    {
        Assert.Equal(metres, KillTiming.FlightMetres(distance, Bolt), 6);
        Assert.Equal(metres / 15, KillTiming.FlightSeconds(distance, Bolt), 6);
    }

    [Fact]
    public void A_spell_s_own_offset_moves_the_origin_and_no_speed_means_no_flight()
    {
        Assert.Equal(7.2, KillTiming.FlightMetres(10, Bolt with { CreateOffsetY = 1.0 }), 6);
        Assert.Equal(0, KillTiming.FlightSeconds(10, Bolt with { Speed = 0 }));
    }

    [Theory]
    [InlineData(0.0, 0.0, 0.0, 0.0)]
    [InlineData(0.617, 0.05, 0.4, 1.067)] // a hands wait after a walk, the send, a turn
    [InlineData(-1.0, 0.05, 0.0, 0.05)] // nothing negative counts
    public void The_first_cast_waits_the_hands_the_send_and_the_turn(double hands, double send, double turn, double seconds) =>
        Assert.Equal(seconds, KillTiming.FirstCastSeconds(hands, send, turn), 9);

    [Theory]
    [InlineData(0.0, 6.72, 1.0, 0.0, 5.72)] // two bolts of 3.36 s at contact: the kill is struck 1.0 s before the second cast's wait ends
    [InlineData(0.5, 6.72, 1.0, 0.11, 6.33)] // with a first-cast wait and 1.6 m of flight
    [InlineData(0.0, 1.52, 1.0, 0.04, 0.56)] // one streak: its gesture and its flight
    public void A_kill_ends_at_its_strike(double first, double casts, double recoil, double flight, double seconds) =>
        Assert.Equal(seconds, KillTiming.KillSeconds(first, casts, recoil, flight), 9);

    /// <summary>
    /// A fight's waits before each cast (FightFacing): the fight's first cast waits the hands and the send; her first cast at a creature turns her through --turn-degrees, a cast at another creature than the one she faces through
    /// --switch-degrees (ACE's GetRotateDelay before the windup, HandleActionCastTargetedSpell, Player_Magic.cs:158-185); a cast at herself turns her nowhere (Player_Magic.cs:151-157). Each row: the foe each cast goes at (-1: her),
    /// and the seconds each waits, the waits 0.6 s, the first turn 0.5 s and a switch 0.8 s.
    /// </summary>
    [Theory]
    [InlineData(new[] { 0, 0, 0 }, new[] { 1.1, 0.0, 0.0 })] // one creature: the first cast's waits and turn, then none
    [InlineData(new[] { 0, 0, 1, 1 }, new[] { 1.1, 0.0, 0.8, 0.0 })] // a target switch after a kill turns her once
    [InlineData(new[] { -1, 0, -1, 0 }, new[] { 0.6, 0.5, 0.0, 0.0 })] // a heal first: the waits, no turn; the bolt after it turns her to the creature, and a heal between bolts turns her nowhere
    [InlineData(new[] { 0, 1, 0, 1 }, new[] { 1.1, 0.8, 0.8, 0.8 })] // a drain at another creature turns her to it and the bolt back
    public void A_fight_s_casts_wait_for_the_first_try_and_turn_at_each_change_of_creature(int[] foes, double[] waits)
    {
        var facing = new FightFacing(0.6, 0.5, 0.8);

        var seconds = foes.Select(foe => facing.Before(foe, out _)).ToArray();

        Assert.Equal(waits, seconds.Select(s => Math.Round(s, 9)));
    }

    /// <summary>
    /// The race of whole casts (ChainTiming): each creature falls at its killing projectile's strike, its last cast's 1.0 s FinishCast wait not counted (Player_Magic.cs:982), and the next one's first cast starts when the server frees
    /// her: two creatures of two 3.3 s casts each, 0.5 s of first-cast waits, a 0.7 s switch, 0.1 s of flight.
    /// </summary>
    [Fact]
    public void The_race_kills_at_the_strike_and_starts_the_next_after_the_recoil()
    {
        var chain = new ChainTiming(0.4, 0.1, 0.7, 1.0, 0.1);

        Assert.Equal(6.2, chain.Strike(0, 6.6), 9); // 0.4 + 0.1 + 6.6 - 1.0 + 0.1
        Assert.Equal(7.1, chain.Next(0, 6.6), 9);
        Assert.Equal(6.4, chain.Strike(1, 6.6), 9); // 0.7 + 6.6 - 1.0 + 0.1, from the second one's start
        Assert.Equal(5.6, new ChainTiming(0, 0, 0, 1.0, 0).Strike(3, 6.6), 9); // contact: the strike at the release
    }

    [Fact]
    public void The_inputs_say_which_were_given()
    {
        var none = KillEnds.Contact.Describe();
        Assert.Contains("at contact (--distance not given", none, StringComparison.Ordinal);
        Assert.Contains("--hands-wait not given", none, StringComparison.Ordinal);

        var given = new KillEnds { Distance = 9.3, HandsWait = 0.52, SendWait = 0.05, TurnDegrees = 35 }.Describe();
        Assert.Contains("9.3 m away at her first cast (--distance)", given, StringComparison.Ordinal);
        Assert.Contains("0.52 s (--hands-wait)", given, StringComparison.Ordinal);
        Assert.Contains("35 degrees (--turn-degrees)", given, StringComparison.Ordinal);
    }
}
