using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Grounds;
using static Lifestone.Client.Tests.Session.Grounds.TwoStoreyGround;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// docs/session.md section 153: the wanted trophy's carrier comes before the timed return (<c>m6-carrier-walk</c>; run 11, the Tusker Barracks, 2026-11-21: 105 walks to the Guard Tusk carrier's slot, 0 arrivals, 27 of its
/// 36 runs of walks ended by a timed return), a carrier walk that stops getting nearer is dropped by name and its carriers rest, and a cell arrived at is looked at again when its slot is back by ACE's rule
/// (<c>m6-respawn-ace-rule</c>). Over the synthetic <see cref="TwoStoreyGround"/>: the top storey is the arrival's, and the Guards (wcid 11) of the low storey stand for the carriers.
/// </summary>
public sealed class GroundTourCarrierTests
{
    [Fact]
    public void The_wanted_carrier_comes_before_the_timed_return_and_a_return_under_way_gives_way()
    {
        // A Slave of the arrival's storey died at 1: due 661 (Top's phase unknown). From L(3) the walk back to T(1) is 60 m, 5.8 s at 10.4 m/s: at 600 the return is due (61 s <= 5.8 + 60).
        var log = new RecordingLogSink();
        var tour = new GroundTour(Build(), Metres, log);
        tour.Killed(Slave, T(1), 1);
        tour.Prefer([Guard], "Guard Tusk");

        Assert.Equal(L(1), tour.Next(L(3), 600)); // the nearest standing carrier slot (L(3) is hers), not T(1)
        Assert.Equal(TourPurpose.Presumed, tour.Purpose);
        Assert.Contains("the wanted trophy's carrier", tour.PurposeNote, StringComparison.Ordinal);
        Assert.Contains("carrier walk 1 of this errand", tour.PurposeNote, StringComparison.Ordinal);
        Assert.Equal(0, tour.Returns);
        Assert.False(tour.Returning);

        // A timed return begun before the item was wanted gives way, named.
        var other = new GroundTour(Build(), Metres, log);
        other.Killed(Slave, T(1), 1);
        Assert.Equal(T(1), other.Next(L(3), 600));
        Assert.True(other.Returning);
        other.Prefer([Guard], "Guard Tusk");
        Assert.Equal(L(1), other.Next(L(3), 601));
        Assert.False(other.Returning);
        Assert.Contains(log.Lines, l => l.Contains("the timed return 1 gives way to the wanted trophy's carrier", StringComparison.Ordinal));
    }

    [Fact]
    public void A_carrier_walk_that_begins_nearer_each_time_goes_on_and_one_that_stops_getting_nearer_is_dropped_by_name()
    {
        // Each walk is cut by a fight (a target's create in a cell with no slot of its own between the asks stands for it: the loop guard starts again) and begun again from where she stands.
        var log = new RecordingLogSink();
        var tour = new GroundTour(Build(), Metres, log);
        tour.Prefer([Guard], "Guard Tusk");
        uint[] nearer = [T(5), T(4), T(3), T(2), T(1), T(0)];
        for (var k = 0; k < nearer.Length; k++)
        {
            Assert.Equal(L(1), tour.Next(nearer[k], 10 * k)); // 80, 70, 60, 50, 40, 30 m
            tour.Created(Slave, T(5), (10 * k) + 1);
        }

        Assert.Equal(nearer.Length, tour.CarrierWalks);
        Assert.Contains("carrier walk 6 of this errand, the nearest begun from 30 m", tour.PurposeNote, StringComparison.Ordinal);
        Assert.Equal(0, tour.CarrierDrops);

        // From one cell, no nearer: the sixth walk in a row that begins no nearer is not made; the carriers rest and the tour goes by its own order.
        var stuck = new GroundTour(Build(), Metres, log);
        stuck.Prefer([Guard], "Guard Tusk");
        var now = 0.0;
        for (var k = 0; k < GroundTour.CarrierStallWalks; k++)
        {
            Assert.Equal(L(1), stuck.Next(T(5), now));
            stuck.Created(Slave, T(5), now + 1);
            now += 10;
        }

        Assert.Equal(T(2), stuck.Next(T(5), now)); // the top storey's nearest standing Slave slot
        Assert.DoesNotContain("carrier", stuck.PurposeNote, StringComparison.Ordinal);
        Assert.Equal(1, stuck.CarrierDrops);
        Assert.Contains(log.Lines, l => l.Contains("the walk to the wanted trophy's carrier is dropped: 6 walks in a row began no nearer than 80 m", StringComparison.Ordinal) && l.Contains("m6-carrier-walk", StringComparison.Ordinal));

        stuck.Created(Slave, T(5), now + 1);
        Assert.NotEqual(L(1), stuck.Next(T(5), now + GroundTour.FailedCellRestSeconds - 1)); // the carriers rest
        stuck.Created(Slave, T(5), now + GroundTour.FailedCellRestSeconds);
        Assert.Equal(L(1), stuck.Next(T(5), now + GroundTour.FailedCellRestSeconds + 1)); // and are sought again, a new errand
        Assert.Equal(1, stuck.CarrierWalks);
    }

    [Fact]
    public void A_cell_arrived_at_is_offered_again_when_its_slot_is_back_by_ACEs_rule()
    {
        // m6-respawn-ace-rule: the slot back at its due time stands in a cell the tour had looked at; the cell is worth a look again.
        var tour = new GroundTour(Build(), Metres, NullLogSink.Instance);
        Assert.Equal(T(1), tour.Next(Arrival, 0));
        tour.LegArrived(T(1), 1); // looked at
        tour.Killed(Slave, T(1), 2); // due 662
        tour.Killed(Slave, T(2), 3); // due 663
        tour.Killed(Slave, T(2), 4); // due 664

        Assert.Equal(T(1), tour.Next(Arrival, 663)); // back by ACE's rule at 662 + 1
        Assert.Equal(TourPurpose.Presumed, tour.Purpose);
        Assert.True(tour.Schedule.IsStanding(0));
    }
}
