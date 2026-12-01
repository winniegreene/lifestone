using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Xunit;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// The kills about to land (the owner's ruling of 2026-11-24; docs/session.md section 140). The live numbers are the race-lost line of 2026-11-24T00:57:21.137Z in the climber's log: health 133 of 266, the incoming 14.4/s, the heal
/// she can sustain 11.6/s, a largest hit of 27, the next heal 3.6 s, her damage 53.6 a second; the bolt's seconds are that cast's Action API time (ms=3311.2), and 162.5 is Crushing Shame's plain hit from the fight-back line beside it.
/// </summary>
public sealed class LosingRaceNearKillTests
{
    private const double BoltSeconds = 3.3112;
    private const double KillPerSecond = 53.6;
    private const double InFlight = 162.5;

    private static LosingRaceInput At133(int attackers, double health, double incoming, RaceAttacker[]? each, bool killMeasured = true) => new(133, incoming, 27, 11.6, 3.6, RecallWayOut.Seconds)
    {
        TrendPerSecond = -incoming,
        IncomingAllPerSecond = incoming,
        Attackers = attackers,
        AttackersHealth = killMeasured ? health : null,
        KillPerSecond = killMeasured ? KillPerSecond : null,
        KillUnknown = killMeasured ? null : "her bolts are not measured yet",
        BoltSeconds = BoltSeconds,
        Each = each,
    };

    private static RaceAttacker Wasp(uint guid, double health, double inFlight, double share, bool killMeasured = true) =>
        new(guid, "White Phyntos Wasp", health, inFlight, killMeasured ? KillPerSecond * BoltSeconds : 0, share);

    [Theory]
    [InlineData(57, true, false, 0)] // her measured kills come first (57 at 53.6/s is 1.1 s, inside the 2.9 s above the line): not lost before the rule
    [InlineData(57, false, false, 1)] // her bolts not measured: the death risk loses the race, but the bolt in flight covers the 57 left and the incoming drops to the survivors' 0
    [InlineData(900, true, true, 0)] // the control: 162.5 in flight and no more cast in the 2.9 s above the line leave 737
    [InlineData(900, false, true, 0)]
    public void One_attacker_with_a_bolt_in_flight_is_a_kill_about_to_land_only_when_the_bolt_covers_it(double health, bool killMeasured, bool lost, int near)
    {
        var input = At133(1, health, 14.4, [Wasp(0x8000721C, health, InFlight, 14.4, killMeasured)], killMeasured);
        var a = LosingRace.Decide(in input);
        Assert.Equal(lost, a.Lost);
        Assert.Equal(near, a.NearKills);
        Assert.Equal(lost || near > 0, LosingRace.Decide(At133(1, health, 14.4, null, killMeasured)).Lost); // without the attackers one by one: lost where the rule holds it
        if (near > 0)
        {
            var words = LosingRace.Words(in input, in a);
            Assert.Contains("the kills about to land, in the 2.9 s above the line (0 cast(s) of 3.3 s fit): 'White Phyntos Wasp' 0x8000721C 57 left against ", words, StringComparison.Ordinal);
            Assert.Contains("the incoming drops to the survivors' 0/s (of 14.4/s) at health 133 after 0 more cast(s) (0.0 s): winning: the race is not lost", words, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_0057_replay_three_wasps_one_at_57_with_a_bolt_in_flight_is_not_lost()
    {
        // the line's kill side: three wasps on her, 238, 57 and 238 left (533 together), the kind's 14.4/s shared by the three of it on her
        var share = 14.4 / 3;
        var input = At133(3, 533, 14.4, [Wasp(0x8000721B, 238, 0, share), Wasp(0x8000721C, 57, InFlight, share), Wasp(0x8000721D, 238, 0, share)]);
        Assert.True(LosingRace.Decide(At133(3, 533, 14.4, null)).Lost); // the live verdict: the death risk, 7.3 s after a largest hit against the 8.1 s the next heal and the way out need
        var a = LosingRace.Decide(in input);
        Assert.False(a.Lost);
        Assert.Equal(1, a.NearKills);
        Assert.True(a.HealHolds); // 11.6 holds the two survivors' 9.6
        Assert.Contains("the survivors' 9.6/s (of 14.4/s)", a.NearWords, StringComparison.Ordinal);
    }

    [Fact]
    public void A_bolt_in_flight_is_its_mean_hit_until_its_damage_line_or_a_line_heard_before_it_was_entered()
    {
        Assert.True(WarSpellData.TryGet(2144, out var row)); // Crushing Shame
        var option = new WarOption("bludgeon", "Crushing Shame", row, 300, 40, false, 55, WarSpellData.EffectSeconds(row.Kind));
        var model = ProjectilesInFlight.DefaultModel;
        var mean = model.MeanHit(option, 391, 1.0);
        var her = new GlobalPosition(0, 0, 0);
        var wasp = new GlobalPosition(1.8, 0, 0);
        const string line = "You crush White Phyntos Wasp for 181 points with Crushing Shame.";

        var flight = new ProjectilesInFlight();
        flight.Enter(0x8000721C, "White Phyntos Wasp", option, mean, her, 1.8, clock: 10, sentAt: 6.7);
        Assert.Equal(mean, flight.DamageOn(0x8000721C, wasp, 10.05, model), 6);
        Assert.True(flight.NoteHit(0x8000721C, "White Phyntos Wasp", line, 10.1, model));
        Assert.Equal(0, flight.DamageOn(0x8000721C, wasp, 10.1, model));

        // a host that hears lines by name: the line came before the cast's confirmation, so the cast takes it when entered
        var early = new ProjectilesInFlight();
        Assert.False(early.NoteHit(0, "White Phyntos Wasp", line, 9.9, model));
        early.Enter(0x8000721C, "White Phyntos Wasp", option, mean, her, 1.8, clock: 10, sentAt: 6.7);
        Assert.Equal(0, early.DamageOn(0x8000721C, wasp, 10.05, model));

        // the flight ends: past its seconds and the margin it counts nothing
        var late = new ProjectilesInFlight();
        late.Enter(0x8000721C, "White Phyntos Wasp", option, mean, her, 1.8, clock: 10, sentAt: 6.7);
        Assert.Equal(0, late.DamageOn(0x8000721C, wasp, 10 + (1.8 / row.SpeedMetresPerSecond) + ProjectilesInFlight.MarginSeconds + 0.01, model));
    }
}
