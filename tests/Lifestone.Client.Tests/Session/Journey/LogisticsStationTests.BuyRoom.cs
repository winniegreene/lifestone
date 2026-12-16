using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// <c>m6-visit-left-a-trip-due</c> (live 2026-12-13 23:33:39 UTC: the check after said a stock trip was still due, the trip ended Succeeded and the villa errand burned the tapers that were left): a visit that leaves a stock line under its trip
/// line gets the one recovery, the buys again from where she stands, and then fails by name, with no way back and no errand.
/// </summary>
public sealed partial class LogisticsStationTests
{
    [Fact]
    public void A_visit_that_leaves_a_stock_trip_due_buys_again_once_then_fails_by_name_and_makes_no_way_back()
    {
        var trip = Make(Den, held: AllLow(GroundCatalog.Get(Den)), sidePacks: 3);
        var taper = trip.Ground.Supplies.Stock.Single(l => l.Name == "Prismatic Taper");
        trip.Shops.Get(trip.Ground.VendorSelling(taper.Wcid)!.Guid).BuyRefusal = "You cannot carry that."; // every buy there is refused: the line stays under its trip line
        var run = trip.Start(forced: true);

        var status = trip.Run(run);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Contains("visit-left-a-trip-due", run.Failure, StringComparison.Ordinal);
        Assert.Equal(1, trip.Lines.Count(l => l.Contains("the one recovery, the buys again from where she stands", StringComparison.Ordinal)));
        Assert.Equal(1, trip.Lines.Count(l => l.Contains("logistics: the recovery resupply ended", StringComparison.Ordinal)));
        Assert.DoesNotContain(trip.Travel.Requests, r => r.Purpose == TravelPurpose.Ground); // no way back to the ground, no errand: the trip's failure is the trip logic's
    }

    [Fact]
    public void A_visit_whose_recovery_buy_cures_the_stock_ends_well_and_goes_back()
    {
        var trip = Make(Den, held: AllLow(GroundCatalog.Get(Den)), sidePacks: 3);
        var taper = trip.Ground.Supplies.Stock.Single(l => l.Name == "Prismatic Taper");
        var shop = trip.Shops.Get(trip.Ground.VendorSelling(taper.Wcid)!.Guid);
        shop.BuyRefusal = "You cannot carry that."; // the first resupply's buys of the line are refused, the recovery's are not
        var run = trip.Start(forced: true);
        var frames = 0;
        var status = ScenarioStatus.Running;
        while (status == ScenarioStatus.Running && frames++ < 4000)
        {
            if (trip.Lines.Any(l => l.Contains("the one recovery, the buys again", StringComparison.Ordinal)))
            {
                shop.BuyRefusal = null;
            }

            status = trip.Run(run, 1);
        }

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Contains(trip.Travel.Requests, r => r.Purpose == TravelPurpose.Ground);
    }
}
