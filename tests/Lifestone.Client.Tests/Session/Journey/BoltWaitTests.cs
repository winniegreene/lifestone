using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The fight-back's wait for a bolt's answer covers the bolt's flight. Live m6r7h (10:32:19.368 to 10:32:21.601): Icy Torment (2136) made for Gout 35.7 m off killed it 2.233 s after its create, past the 2 s wait that had
/// already booked a shot_disagreement; 10:30:40.194 the same bolt at Crude Monouga 65.4 m off, a 4.4 s flight at the create's 15 m/s, was waited for 2 s.
/// </summary>
public sealed class BoltWaitTests
{
    [Theory]
    [InlineData(35.7, 2.233)]
    [InlineData(65.4, 4.36)]
    public void The_wait_outlasts_the_flight_of_a_bolt_at_range(double metres, double flightSeconds)
    {
        var wait = Skirmish.BoltWaitFor(2136, metres);

        Assert.True(wait > flightSeconds, $"the wait {wait:0.00} s ends before the bolt's {flightSeconds:0.00} s flight");
        Assert.Equal((metres / 15.0) + 2.0, wait, 6);
    }

    [Fact]
    public void A_missing_range_cannot_hold_a_quest_fight_open_after_a_miss()
    {
        Assert.Equal(10.0, Skirmish.BoltWaitFor(2129, double.MaxValue));
        Assert.Equal(10.0, Skirmish.BoltWaitFor(2136, double.PositiveInfinity));
        Assert.Equal(2.0, Skirmish.BoltWaitFor(2136, double.NaN));
    }

    [Fact]
    public void A_spell_with_no_projectile_row_or_no_distance_waits_the_bound_alone()
    {
        Assert.Equal(2.0, Skirmish.BoltWaitFor(uint.MaxValue, 40.0));
        Assert.Equal(2.0, Skirmish.BoltWaitFor(2136, 0.0));
    }
}
