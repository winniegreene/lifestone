using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using static Lifestone.Client.Tests.Session.Grounds.TwoStoreyGround;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// M6 hold where they come (the owner's decision of 2026-11-22; docs/session.md section 156): on a ground whose profile names a hold spot, the tour walks to it and holds there instead of walking to find its creatures
/// (<c>--fight-hold-spot=on</c>); report logs each walk the hold would not make and walks as before; off is the tour of before. Over the synthetic <see cref="TwoStoreyGround"/> with a hold spot in T(4), and the four tusker profiles.
/// </summary>
public sealed class GroundTourHoldSpotTests
{
    private static readonly uint Spot = T(4);

    private static GroundTour Tour(HoldSpotMode mode, ILogSink? log = null, Func<uint, uint, double>? metres = null) =>
        new(Build() with { HoldSpots = [new HoldSpot(Spot, Vector3.Zero)] }, metres ?? Metres, log ?? NullLogSink.Instance) { HoldSpot = mode };

    [Fact]
    public void On_the_tour_walks_to_the_hold_spot_and_holds_there_while_slaves_stand_elsewhere()
    {
        var tour = Tour(HoldSpotMode.On);

        Assert.Equal(Spot, tour.Next(Arrival, 0)); // not T(1), the nearest standing slot
        Assert.Equal(TourPurpose.Spot, tour.Purpose);
        Assert.Equal(Spot, tour.Next(Spot, 1));
        Assert.Equal(TourPurpose.Hold, tour.Purpose);
        Assert.Contains("at the hold spot", tour.PurposeNote, StringComparison.Ordinal);
        Assert.Equal(1, tour.SpotWalks);
    }

    [Fact]
    public void On_no_presumed_slot_or_timed_return_takes_her_off_the_spot_and_a_walk_elsewhere_brings_her_back()
    {
        var tour = Tour(HoldSpotMode.On);
        tour.Killed(Slave, T(1), 1);
        tour.Killed(Slave, T(2), 2);

        Assert.Equal(Spot, tour.Next(L(5), 3)); // from the low storey (a loot or self-defence walk took her there): back to the spot, not the low storey's guards
        Assert.Equal(TourPurpose.Spot, tour.Purpose);
        Assert.Equal(Spot, tour.Next(Spot, 700)); // the top's slaves due: still the hold
        Assert.Equal(TourPurpose.Hold, tour.Purpose);
        Assert.Equal(0, tour.Returns);
    }

    [Fact]
    public void On_a_spot_no_walk_reaches_leaves_the_tours_own_walk_and_says_why()
    {
        var log = new RecordingLogSink();
        var tour = Tour(HoldSpotMode.On, log, (a, b) => a == Spot || b == Spot ? double.PositiveInfinity : Metres(a, b));

        Assert.Equal(T(1), tour.Next(Arrival, 0));
        Assert.Equal(TourPurpose.Presumed, tour.Purpose);
        Assert.Equal(1, tour.SpotUnreached);
        Assert.Contains(log.Lines, l => l.Contains("hold spot: 0x0A0A0104 cannot be walked to now", StringComparison.Ordinal) && l.Contains("no walk on the room graph", StringComparison.Ordinal));
    }

    [Fact]
    public void On_a_wanted_trophys_carrier_is_walked_to_before_the_hold_and_then_she_goes_back()
    {
        var log = new RecordingLogSink();
        var tour = Tour(HoldSpotMode.On, log);
        tour.Prefer([Guard], "the test's item");

        Assert.Equal(L(1), tour.Next(Spot, 0)); // the carrier's nearest standing slot, a storey down
        Assert.Contains("the wanted trophy's carrier", tour.PurposeNote, StringComparison.Ordinal);
        Assert.Contains(log.Lines, l => l.Contains("tour: hold spot: the wanted trophy's carrier is walked to before the hold", StringComparison.Ordinal));
        tour.Killed(Guard, L(1), 1);
        tour.Killed(Guard, L(3), 2);
        tour.Killed(Guard, L(5), 3);
        Assert.Equal(Spot, tour.Next(L(5), 4)); // no carrier stands: back to the spot
        Assert.Equal(TourPurpose.Spot, tour.Purpose);
        Assert.Contains("carrier_walks=1", tour.SpotFields, StringComparison.Ordinal);
    }

    [Fact]
    public void Report_walks_as_before_and_logs_each_walk_the_hold_would_not_make()
    {
        var log = new RecordingLogSink();
        var tour = Tour(HoldSpotMode.Report, log);

        Assert.Equal(T(1), tour.Next(Arrival, 0));
        Assert.Equal(TourPurpose.Presumed, tour.Purpose);
        Assert.Equal(1, tour.SpotPassed);
        Assert.Contains(log.Lines, l => l.Contains("tour: hold spot (report-only): the hold would walk to its spot 0x0A0A0104 (40 m on the room graph) and hold instead of this walk to 0x0A0A0101 (purpose presumed", StringComparison.Ordinal));
        Assert.Contains("walks_the_hold_would_not_make=1", tour.SpotFields, StringComparison.Ordinal);
    }

    [Fact]
    public void Off_is_the_tour_of_before_and_names_no_spot()
    {
        var log = new RecordingLogSink();
        var off = Tour(HoldSpotMode.Off, log);
        var plain = new GroundTour(Build(), Metres, NullLogSink.Instance);

        Assert.Equal(plain.Next(Arrival, 0), off.Next(Arrival, 0));
        Assert.Equal(plain.Purpose, off.Purpose);
        Assert.Null(off.SpotFields);
        Assert.DoesNotContain(log.Lines, l => l.Contains("hold spot", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("tusker-quarters", 0x5B4A011Du)]
    [InlineData("tusker-armory", 0x594801A3u)]
    [InlineData("tusker-barracks", 0x5A480199u)]
    [InlineData("tusker-holding", 0x5B480380u)]
    public void The_tusker_grounds_hold_the_maps_best_spot_for_her_at_level_69(string key, uint cell)
    {
        var ground = GroundCatalog.Get(key);
        var spot = Assert.Single(ground.HoldSpots);
        Assert.Equal(cell, spot.Cell);
        Assert.True(ground.StoreyOf(cell) >= 0, "the spot stands on one of the profile's storeys");
        Assert.False(ground.NoGo.Contains(cell), "the spot is no no-go cell");
    }

    [Fact]
    public void The_option_defaults_to_report_and_takes_off_and_on()
    {
        Assert.Equal(HoldSpotMode.Report, FightOptions.FromArguments([]).HoldSpot);
        Assert.Equal(HoldSpotMode.On, FightOptions.FromArguments(CommandLineArgument.ParseAll(["--fight-hold-spot=on"])).HoldSpot);
        Assert.Equal(HoldSpotMode.Off, FightOptions.FromArguments(CommandLineArgument.ParseAll(["--fight-hold-spot=off"])).HoldSpot);
        Assert.Contains("hold_spot=on", FightOptions.FromArguments(CommandLineArgument.ParseAll(["--fight-hold-spot=on"])).ToString(), StringComparison.Ordinal);
    }
}
