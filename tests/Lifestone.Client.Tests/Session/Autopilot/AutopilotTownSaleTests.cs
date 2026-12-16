using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Net.Session;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The town stop's sale over the scripted ACE of <see cref="AutopilotRig"/> (docs/session.md section 149, "The town stop's sale"), after a live log (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>): at home after a
/// recall (18:13:53 UTC) at 108% of her capacity (the audit's load line, 18:14:05), under the Barracks' trip line of 150%, with 3,845 burden she could sell (18:11:32: "sell_loot=3845 ... capacity=18300"), she walked out carrying it. The
/// rig scripts the den's way out, so the shape is moved under the den's own trip line (85%): the same capacity and the same 3,845 burden of loot that sells, at 82%, where no trip is called. On, she sells it at a home vendor before the
/// buff pass and the way out, with no trip or recall, and the default is on; report writes one countable line and sells nothing; off changes nothing. The read at the log's own numbers is <c>ResupplyStationTests</c>' own.
/// </summary>
public sealed class AutopilotTownSaleTests(ITestOutputHelper output)
{
    /// <summary>
    /// At home with everything proven, the kit held, Strength 122 (150 x 122 = 18,300, <c>EncumbranceSystem.EncumbranceCapacity</c>, the log's capacity), 15,000 burden (82%, under the den's trip line) and five gems of 769 burden each
    /// (3,845) that only Monyra the Jeweler of Holtburg buys.
    /// </summary>
    private ApWorld R6(out List<uint> gems)
    {
        var w = new ApWorld(Den, output)
        {
            Prime = c =>
            {
                c.Facts.LifestoneTied = true;
                c.Facts.SetPortalTie(Den, PortalTie.Tied);
            },
        };
        w.OwnKit();
        gems = SaleGems(w);
        return w;
    }

    /// <summary>
    /// Strength 122 (150 x 122 = 18,300, <c>EncumbranceSystem.EncumbranceCapacity</c>, the log's capacity), 15,000 burden (82%) and five gems of 769 burden each (3,845) that only Monyra the Jeweler of Holtburg buys, in her pack. Returns
    /// the gems' guids, which start at <paramref name="first"/>: a range of the caller's own, as the session's sale memory is one for the whole test run and the rigs' guid counters give every test the same guids.
    /// </summary>
    /// <param name="w">The world.</param>
    /// <param name="first">The first gem's guid.</param>
    internal static List<uint> SaleGems(ApWorld w, uint first = 0x8F7F0000)
    {
        var vendor = w.Trip.Vendor;
        var gems = new List<uint>();
        for (var i = 0; i < 5; i++)
        {
            var guid = first + (uint)i;
            var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: "Black Garnet", itemType: 0x800);
            vendor.H.R.Reducer.OnCreateObject(
                vendor.H.R.Context,
                basis with { Weenie = basis.Weenie with { Header = WeenieHeaderFlags.Container | WeenieHeaderFlags.Value | WeenieHeaderFlags.Burden, WeenieClassId = 2394, ContainerId = VendorRig.Player, Value = 373, Burden = 769 } },
                isUpdate: false);
            vendor.Put(guid);
            gems.Add(guid);
        }

        vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute(1, 1, 0, 122, 0)); // Strength: 0 ranks over a start of 122
        vendor.R.PrivateInt(PlayerInventory.EncumbranceProperty, 15_000);
        return gems;
    }

    private static AutopilotOptions Options(string mode) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(mode == "default" ? [] : ["--autopilot-town-sale=" + mode]));

    [Theory]
    [InlineData("on")]
    [InlineData("report")]
    [InlineData("off")]
    [InlineData("default")]
    public void At_home_under_the_trip_line_with_loot_that_sells_she_sells_at_a_home_vendor_before_the_way_out_only_when_on(string mode)
    {
        var w = R6(out var gems);
        var options = Options(mode);
        Assert.Empty(options.Errors);
        var autopilot = w.Autopilot(options);

        w.Run(autopilot, a => Kinds(w).Contains("den-travel"));

        var before = Kinds(w).TakeWhile(k => k != "den-travel").ToArray();
        var shadows = w.Lines.Where(l => l.StartsWith("town-sale-shadow:", StringComparison.Ordinal)).ToList();
        var load = Assert.Single(w.Lines, l => l.StartsWith("autopilot audit load: ", StringComparison.Ordinal));
        var held = gems.Count(g => w.Trip.Vendor.State.Self.Inventory.Contains(g));
        Assert.DoesNotContain(before, k => k is "logistics" or "recall-home" or "buy-trip" or "rung-change"); // no trip, recall or hop for a sale
        switch (mode)
        {
            case "on" or "default": // on by default
                Assert.Equal(["town-sale", "buff"], before); // the sale first, then her pass, then the way out
                Assert.Equal(0, held);
                Assert.Empty(shadows);
                Assert.Contains("the stop at home sells 5 item(s), burden 3845, load 82% -> 61%, before she heads out; the burden line ", load, StringComparison.Ordinal);
                Assert.All(w.Trip.Travel.Requests, r => Assert.True(r.Purpose == TravelPurpose.Bind || (r.Purpose == TravelPurpose.Vendor && r.Destination.Name is "Monyra the Jeweler" or "Archmage Cindrue"), $"{r.Purpose} {r.Destination.Name}")); // in town: the step off the lifestone, the one buyer, and the note seller for the sale's coin
                Assert.Contains(w.Lines, l => l.StartsWith("town sale: check after: sold=5 ", StringComparison.Ordinal));
                break;
            case "report":
                Assert.Equal(["buff"], before);
                Assert.Equal(5, held);
                var shadow = Assert.Single(shadows);
                Assert.StartsWith("town-sale-shadow: stop=home after the start town=Holtburg items=5 burden=3845 load=82%->61% (15000 of 18300 -> 11155) vendors=Monyra the Jeweler (5 items, burden 3845, ", shadow, StringComparison.Ordinal);
                Assert.Equal(0, w.Trip.Shops.Sells);
                Assert.Contains("report only: the stop at home would sell 5 item(s), burden 3845, load 82% -> 61%", load, StringComparison.Ordinal);
                break;
            case "off":
                Assert.Equal(["buff"], before);
                Assert.Equal(5, held);
                Assert.Empty(shadows);
                Assert.Equal(0, w.Trip.Shops.Sells);
                Assert.DoesNotContain(w.Lines, l => l.Contains("town sale", StringComparison.Ordinal) || l.Contains("town-sale", StringComparison.Ordinal));
                Assert.DoesNotContain("the stop at home", load, StringComparison.Ordinal);
                break;
        }
    }

    [Fact]
    public void At_home_with_nothing_a_vendor_of_the_town_buys_the_stop_sells_nothing_and_walks_nowhere_and_asks_once_a_stay()
    {
        var w = new ApWorld(Den, output)
        {
            Prime = c =>
            {
                c.Facts.LifestoneTied = true;
                c.Facts.SetPortalTie(Den, PortalTie.Tied);
            },
        };
        w.OwnKit();
        w.Trip.Own("Odd Thing", 9_999, 0x4000000, 50); // a type no vendor of Holtburg buys
        var autopilot = w.Autopilot(Options("on"));

        w.Run(autopilot, a => Kinds(w).Contains("den-travel"));

        Assert.Equal(["buff", "den-travel"], Kinds(w));
        Assert.Equal(0, w.Trip.Shops.Sells);
        Assert.DoesNotContain(w.Trip.Travel.Requests, r => r.Purpose == TravelPurpose.Vendor);
        Assert.Single(w.Lines, l => l.StartsWith("town sale: home after the start: nothing to sell: the verdict sells nothing a vendor of Holtburg buys", StringComparison.Ordinal));
    }

    /// <summary>
    /// A move-on's restart in town is no new stay at home (Dora, <c>cache/dora/options-report/game-console.txt</c>, 21:11:25 UTC: the restart after the start's trip asked the sale again). The run that asked the stay's sale
    /// hands that over, and the next run, started where she stands, does not ask it again.
    /// </summary>
    [Fact]
    public void A_restart_in_town_hands_the_stays_sale_over_and_the_next_run_does_not_ask_it_again()
    {
        var w = R6(out var gems);
        var options = Options("report");
        var first = w.Autopilot(options);
        w.Run(first, _ => Kinds(w).Contains("buff"));
        first.RequestStop("test");
        w.Run(first);
        var handOver = first.HandOver;
        Assert.True(handOver.TownSaleAsked);

        var made = Kinds(w).Length;
        var second = new AutopilotScenario(options, w.Factory, w.Context(), handOver: handOver);
        w.Run(second, _ => Kinds(w, made).Contains("den-travel"));

        Assert.Single(w.Lines, l => l.StartsWith("town-sale-shadow:", StringComparison.Ordinal)); // the first run's, and only it
        Assert.Contains(w.Lines, l => l.Contains("town_sale=asked this stay", StringComparison.Ordinal));
        Assert.DoesNotContain("town-sale", Kinds(w, made));
        Assert.Equal(5, gems.Count(g => w.Trip.Vendor.State.Self.Inventory.Contains(g)));
    }
}
