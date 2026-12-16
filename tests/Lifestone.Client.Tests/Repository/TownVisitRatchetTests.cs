using System.Text.RegularExpressions;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// The town visit's guard (docs/autopilot-rules.md, "The town visit's order"): no vendor buy or vendor sell at home is made outside the one visit. Every walk to a vendor of the visit goes through
/// <c>TownVisitStops</c>, and a vendor send (the quartermaster counter's buy and sell, or the action API's) outside the visit's own files is held at a ceiling with the reason it is not the visit. A new copy fails here; a
/// path folded into the visit lowers its ceiling.
/// </summary>
public sealed class TownVisitRatchetTests
{
    private const string Session = "src/Lifestone.Client/Session/";
    private const string Visit = Session + "Scenarios/Journey/ResupplyStation";

    private static readonly Regex Sends = new(@"VendorCounter\.(Buy|Sell|SendBuy|SendSell)\(|Actions\.(Buy|Sell)\(", RegexOptions.Compiled);

    /// <summary>The files outside the visit that still send a buy or a sell, with their ceilings and why each is not the visit.</summary>
    private static readonly Dictionary<string, (int Ceiling, string Why)> Outside = new(StringComparer.Ordinal)
    {
        [Session + "Scenarios/Journey/ShopStations.cs"] = (5, "the fresh start's journey: the one exception (the academy, the first shopping at Holtburg's shops)"),
        [Session + "Scenarios/HuntScenario.Vendor.cs"] = (2, "the melee and archer start journeys' own vendor step (the fresh start), not a visit"),
        [Session + "Scenarios/Journey/BuyTripStation.cs"] = (1, "the buy trip: a trip to another town's archmage for one carried line, not a visit at home"),
        [Session + "Scenarios/Journey/QuestStation.cs"] = (1, "a quest's own buy step at the quest's vendor, where the quest sends her, not a visit at home"),
        [Session + "Housing/LockpickBuyStation.cs"] = (1, "the villa's lockpick from the Merchant, not a town visit"),
        [Session + "Quartermaster/VendorCounter.cs"] = (2, "the counter itself, the one place a buy and a sell are sent"),
    };

    [Fact]
    public void No_vendor_buy_or_sell_is_sent_outside_the_one_visit_but_where_a_named_reason_holds_it()
    {
        var counted = 0;
        foreach (var path in CheckoutFiles.CSharpUnder(Session))
        {
            if (path.StartsWith(Visit, StringComparison.Ordinal))
            {
                continue; // the visit's own files
            }

            var n = Sends.Matches(CheckoutFiles.ReadCSharpCode(path)).Count;
            counted += n;
            var ceiling = Outside.TryGetValue(path, out var held) ? held.Ceiling : 0;
            Assert.True(n <= ceiling, $"{path}: {n} vendor buy or sell send(s), the ceiling is {ceiling}: a path that buys or sells at home goes through the one town visit (ResupplyRun.TownVisitStops); a new exception needs the owner's word");
        }

        Assert.True(counted >= Outside.Sum(o => o.Value.Ceiling) - 2, $"only {counted} send(s) found: the scan no longer sees them");
    }

    [Fact]
    public void Every_walk_to_a_vendor_of_the_visit_is_made_by_the_one_route_loop()
    {
        var calls = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var path in CheckoutFiles.CSharpUnder(Visit.Replace("/ResupplyStation", "/", StringComparison.Ordinal)).Where(p => p.Contains("/ResupplyStation", StringComparison.Ordinal)))
        {
            var n = Regex.Matches(CheckoutFiles.ReadCSharpCode(path), @"(?<!IEnumerable<ActionHandle\?> )\bVisitVendor\(").Count;
            if (n > 0)
            {
                calls[path] = n;
            }
        }

        Assert.Equal([Session + "Scenarios/Journey/ResupplyStation.TownVisit.cs"], calls.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(1, calls[Session + "Scenarios/Journey/ResupplyStation.TownVisit.cs"]);
    }

    [Fact]
    public void The_trip_starts_the_visit_and_the_one_named_taper_buy_back_and_the_next_rungs_stock_walks_to_no_vendor()
    {
        var code = CheckoutFiles.ReadCSharpCode(Session + "Scenarios/Journey/LogisticsStation.cs");

        // the visit, and the buy-back of the tapers she handed the bot: the one named exception to the buffs being last and to each store once (the owner, 2026-12-11: infrequent, and leaving her short would cut her time out of town)
        Assert.Equal(2, Regex.Matches(code, @"new ResupplyStation\(").Count);
        Assert.Single(Regex.Matches(code, @"foreach \(var h in BuyBack\("));
        Assert.DoesNotContain("_nextResupply", code, StringComparison.Ordinal);
    }
}
