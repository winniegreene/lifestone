using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 14 T (the sprint of 2026-11-12: fights of 19 s and 14 s, each ended by a trip of over eight minutes): the minimum fight stint (<see cref="TripStint"/>). For its seconds after the run began or a trip ended, the counters' trip
/// waits, named once; a stop line is never held.
/// </summary>
public sealed class AutopilotTripStintTests(ITestOutputHelper output)
{
    private const string HeldLine = "autopilot fight: trip held back by the minimum stint: ";

    [Fact]
    public void The_stint_counts_from_the_runs_start_then_from_each_trips_end_and_names_a_trigger_once_a_stint()
    {
        var stint = new TripStint();
        Assert.Equal(900, TripStint.DefaultSeconds);
        Assert.Equal(TripStint.DefaultSeconds, stint.Seconds);

        Assert.True(stint.Holds(19)); // the sprint's first fight: 19 s
        Assert.False(stint.AfterTrip);
        Assert.Equal(881, stint.Left(19));
        Assert.True(stint.SayOnce("sale"));
        Assert.False(stint.SayOnce("sale")); // once a stint
        Assert.True(stint.SayOnce("learn:Flame Bolt III")); // another trigger is another line
        Assert.Equal(2, stint.Held);
        Assert.True(stint.Holds(899.9));
        Assert.False(stint.Holds(900));

        stint.TripEnded(1_000);
        Assert.True(stint.AfterTrip);
        Assert.True(stint.Holds(1_013)); // the second fight: 13 s after the trip
        Assert.True(stint.SayOnce("sale")); // a new stint names it again
        Assert.False(stint.Holds(1_900));
        Assert.Equal(0, stint.Left(2_000));

        var off = new TripStint(0);
        Assert.False(off.Holds(0));
        Assert.Equal(0, new TripStint(-5).Seconds);
    }

    [Fact]
    public void A_taper_line_under_its_trip_line_inside_the_stint_is_not_held_and_the_trip_is_made_at_once()
    {
        var ground = GroundCatalog.Get(Den);
        var low = TaperLine(ground);
        var lowered = false;
        var w = new ApWorld(Den, output, atHome: false, onKill: (world, _) => // the first kill uses the taper up to one under its trip line
        {
            if (!lowered)
            {
                lowered = true;
                world.SetHeld(low.Wcid, low.TripUnder - 1);
            }
        })
        { MinStintSeconds = 300 };
        var autopilot = w.Autopilot(new AutopilotOptions());
        Assert.Equal(300, autopilot.MinStintSeconds);
        w.Run(autopilot, a => lowered);
        var until = w.Now + 60;

        w.Run(autopilot, a => w.Factory.Made.Any(s => s.Kind == StationKinds.Logistics) || w.Now >= until);

        Assert.Contains(w.Factory.Made, s => s.Kind == StationKinds.Logistics); // inside the 300 s stint, a minute after the line was crossed
        Assert.True(autopilot.StintLeftSeconds is null or > 0 || w.Now < until);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith(HeldLine, StringComparison.Ordinal)); // the stint never held it
        Assert.Contains(w.Lines, l => l.Contains("the counters say a trip is due: " + low.Name, StringComparison.Ordinal));
        autopilot.RequestStop("test");
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot));
    }

    [Fact]
    public void Each_hold_says_the_words_the_trigger_has_always_logged()
    {
        var words = new Dictionary<TripHold, string>
        {
            [TripHold.None] = string.Empty,
            [TripHold.Loop] = "the trip loop's hold",
            [TripHold.Stint] = "the minimum stint",
            [TripHold.SaleFloor] = "the sale's floor",
            [TripHold.BotHour] = "the buff bot's hour",
            [TripHold.Lull] = "the lull",
            [TripHold.FocusAside] = "the focus's set-aside",
        };

        Assert.Equal(Enum.GetValues<TripHold>().Order(), words.Keys.Order()); // every hold is in the table
        foreach (var (hold, said) in words)
        {
            Assert.Equal(said, hold.Words());
        }
    }

    [Fact]
    public void A_line_under_its_stop_line_stops_nothing_and_is_named()
    {
        var ground = GroundCatalog.Get(Den);
        var stop = ground.Supplies.Stock.First(l => l.StopUnder > 0);
        var lowered = false;
        var w = new ApWorld(Den, output, atHome: false, onKill: (world, _) =>
        {
            if (!lowered)
            {
                lowered = true;
                world.SetHeld(stop.Wcid, stop.StopUnder - 1);
            }
        })
        { MinStintSeconds = TripStint.DefaultSeconds };
        var autopilot = w.Autopilot(new AutopilotOptions());

        w.Run(autopilot, a => a.StopName is not null || w.Factory.Made.Any(s => s.Kind == StationKinds.Logistics), 20000);

        // The owner's ruling of 2026-11-24 (docs/autopilot-rules.md, "A missing supply never stops the climb"): before it the den mage's stop line ended the run by name; now it is named and the run goes on.
        Assert.Null(autopilot.StopName);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot fight: supply-short: " + stop.Name + ": ", StringComparison.Ordinal));
    }
}
